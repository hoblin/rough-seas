using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RoughSeas.Logging;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace RoughSeas.SeaAndWeather;

public class SeaMapServer(SeaWeatherSystem sea, ICoreServerAPI sapi)
{
    private const int TickMilliseconds = 250;

    internal static readonly (double X, double Z)[] CellSamples = [(0.5, 0.5), (0.25, 0.25), (0.75, 0.25), (0.25, 0.75), (0.75, 0.75)];

    private readonly Dictionary<(int X, int Z), DateTime> sent = [];
    private Task<SeaMapSnapshot>? building;
    private IServerNetworkChannel channel = null!;

    private SeaMapConfig Config => sea.Config.Map;

    /// <summary>The map as the clients near it hold it, from the snapshots sent them.</summary>
    public SeaMap Sent { get; } = new(sea.Config, sea.Clock, () => sapi.WorldManager.RegionSize, () => sapi.World.ElapsedMilliseconds / 1000.0,
        () => sapi.World.Calendar?.HoursPerDay ?? 24);

    private SeaModel Model => sea.Model;

    public void Start()
    {
        channel = sapi.Network.GetChannel(SeaWeatherSystem.Channel);
        sapi.Event.RegisterGameTickListener(_ => Send(), TickMilliseconds);
    }

    public SeaMapSnapshot Snapshot(int regionX, int regionZ)
    {
        var regionSize = sapi.WorldManager.RegionSize;
        var side = regionSize / Config.CellBlocks;
        var samples = new SeaSample[side * side];
        for (var cellZ = 0; cellZ < side; cellZ++)
        for (var cellX = 0; cellX < side; cellX++)
        {
            samples[cellZ * side + cellX] = Cell(regionX * regionSize + cellX * Config.CellBlocks, regionZ * regionSize + cellZ * Config.CellBlocks);
        }
        var now = sea.Clock.Hours;
        var firstSlot = (long)Math.Floor(now / sea.Config.SeaSampleHours) - 1;
        var wettest = Enumerable.Range(0, samples.Length).MaxBy(i => samples[i].WaveHeight);
        var (wetX, wetZ) = (regionX * regionSize + wettest % side * Config.CellBlocks, regionZ * regionSize + wettest / side * Config.CellBlocks);
        var water = samples[wettest].WaveHeight > 0 ? CellSamples.Select(at => (wetX + at.X * Config.CellBlocks, wetZ + at.Z * Config.CellBlocks)).ToArray() : [];
        var generations = Enumerable.Range(0, 3).Select(i => Model.GenerationOf(regionX, regionZ, firstSlot + i, water)).ToArray();
        return SeaMapSnapshot.Of(regionX, regionZ, now, Model.RegionMps(regionX, regionZ), side, samples, firstSlot, generations);
    }

    private SeaSample Cell(double x, double z)
    {
        var centre = Model.Sample(x + 0.5 * Config.CellBlocks, z + 0.5 * Config.CellBlocks);
        if (centre.EverydayWaveHeight <= 0)
        {
            var (everydayHeight, everydayPeriod) = Model.EverydayWavesIn(x, z, Config.CellBlocks);
            centre = centre with { EverydayWaveHeight = everydayHeight, EverydayWavePeriod = everydayPeriod };
        }
        if (centre.WaveHeight > 0) return centre;
        var (height, period) = CellSamples.Skip(1)
            .Select(at => Model.WavesAt(x + at.X * Config.CellBlocks, z + at.Z * Config.CellBlocks))
            .FirstOrDefault(waves => waves.Height > 0);
        return height > 0 ? centre with { WaveHeight = height, WavePeriod = period } : centre;
    }

    private void Send()
    {
        using var _ = sea.Budget.Measure();
        var players = sapi.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(player => player.Entity != null).ToArray();
        var wanted = players.SelectMany(player => Around(player)).ToHashSet();
        foreach (var gone in sent.Keys.Where(region => !wanted.Contains(region)).ToArray()) sent.Remove(gone);

        if (building is { IsCompleted: true } done)
        {
            building = null;
            if (done.IsFaulted) sea.Logs().Error(done.Exception!);
            else Deliver(done.Result, players);
        }
        if (building != null) return;

        var due = DateTime.UtcNow - TimeSpan.FromSeconds(Config.UpdateSeconds);
        var next = wanted.Where(region => !sent.TryGetValue(region, out var at) || at < due)
            .Where(region => sapi.WorldManager.GetMapRegion(region.X, region.Z) != null)
            .OrderBy(region => sent.GetValueOrDefault(region))
            .Cast<(int X, int Z)?>()
            .FirstOrDefault();
        if (next is not { } region) return;
        sent[region] = DateTime.UtcNow;
        building = Task.Run(() => Snapshot(region.X, region.Z));
    }

    private void Deliver(SeaMapSnapshot snapshot, IServerPlayer[] players)
    {
        var region = (snapshot.RegionX, snapshot.RegionZ);
        var data = SerializerUtil.Serialize(snapshot);
        var near = players.Where(player => Around(player).Contains(region)).ToArray();
        if (near.Length > 0) channel.SendPacket(snapshot, data, near);
        Sent.Receive(snapshot);
        sapi.WorldManager.GetMapRegion(snapshot.RegionX, snapshot.RegionZ)?.SetModdata(SeaMapSnapshot.ModdataKey, data);
        sent[region] = DateTime.UtcNow;
    }

    private IEnumerable<(int X, int Z)> Around(IServerPlayer player)
    {
        var regionSize = sapi.WorldManager.RegionSize;
        var regionX = (int)player.Entity.Pos.X / regionSize;
        var regionZ = (int)player.Entity.Pos.Z / regionSize;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            yield return (regionX + dx, regionZ + dz);
        }
    }
}
