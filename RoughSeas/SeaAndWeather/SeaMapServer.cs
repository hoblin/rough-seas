using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RoughSeas.Logging;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.Util;

namespace RoughSeas.SeaAndWeather;

public class SeaMapServer(SeaWeatherSystem sea, ICoreServerAPI sapi)
{
    private const int TickMilliseconds = 250;

    internal static readonly (double X, double Z)[] CellSamples = [(0.5, 0.5), (0.25, 0.25), (0.75, 0.25), (0.25, 0.75), (0.75, 0.75)];

    private readonly Dictionary<(int X, int Z), DateTime> sent = [];
    private readonly Dictionary<(int X, int Z), Task<SeaMapSnapshot>> building = [];
    private readonly Dictionary<(int X, int Z), DateTime> farSent = [];
    private Task<SkyField[]>? farBuilding;
    private readonly FarSky far = new(sea, sapi);
    private bool forgetting;
    private IServerNetworkChannel channel = null!;

    private SeaMapConfig Config => sea.Config.Map;

    /// <summary>The map as the clients near it hold it, from the snapshots sent them.</summary>
    public SeaMap Sent { get; } = new(sea.Config, sea.Clock, () => sapi.WorldManager.RegionSize, () => sapi.World.ElapsedMilliseconds / 1000.0,
        () => sea.BlockMetres, () => sapi.World.Calendar?.HoursPerDay ?? 24);

    private SeaModel Model => sea.Model;

    /// <summary>Clears the model's caches once no snapshot is being built, so none built from what was forgotten is kept or sent.</summary>
    public void Forget() => forgetting = true;

    public void Start()
    {
        channel = sapi.Network.GetChannel(SeaWeatherSystem.Channel);
        sapi.Event.RegisterGameTickListener(_ => Send(), TickMilliseconds);
        sapi.Event.MapRegionLoaded += (_, region) => Sent.Restore(region, sea);
    }

    public SeaMapSnapshot Snapshot(int regionX, int regionZ)
    {
        var regionSize = sapi.WorldManager.RegionSize;
        var side = regionSize / Config.CellBlocks;
        var samples = new SeaSample[side * side];
        var now = sea.Clock.Hours;
        var started = DateTime.UtcNow;
        for (var cellZ = 0; cellZ < side; cellZ++)
        for (var cellX = 0; cellX < side; cellX++)
        {
            samples[cellZ * side + cellX] = Cell(regionX * regionSize + cellX * Config.CellBlocks, regionZ * regionSize + cellZ * Config.CellBlocks, now);
        }
        var firstSlot = (long)Math.Floor(now / sea.Config.SeaSampleHours) - 1;
        var wettest = Enumerable.Range(0, samples.Length).MaxBy(i => samples[i].WaveHeight);
        var (wetX, wetZ) = (regionX * regionSize + wettest % side * Config.CellBlocks, regionZ * regionSize + wettest / side * Config.CellBlocks);
        var water = samples[wettest].WaveHeight > 0 ? CellSamples.Select(at => (wetX + at.X * Config.CellBlocks, wetZ + at.Z * Config.CellBlocks)).ToArray() : [];
        var generations = Enumerable.Range(0, 3).Select(i => Model.GenerationOf(regionX, regionZ, firstSlot + i, water)).ToArray();
        var untilStale = now + sea.Clock.HoursIn(Config.UpdateSeconds) + sea.Clock.HoursAt(Config.StaleSeconds);
        var storms = Model.Weather.SmallStorms.Reaching(regionX * regionSize, regionZ * regionSize, (regionX + 1) * regionSize, (regionZ + 1) * regionSize, now, untilStale);
        sea.Log("snapshot of region {0} {1} at hour {2:F2}, {3} storms: {4:F0} ms", regionX, regionZ, now, storms.Length, (DateTime.UtcNow - started).TotalMilliseconds);
        return SeaMapSnapshot.Of(regionX, regionZ, now, Model.RegionMps(regionX, regionZ, now), side, samples, firstSlot, generations, StormsNear.Of(storms));
    }

    private SeaSample Cell(double x, double z, double hours)
    {
        var centre = Model.Sample(x + 0.5 * Config.CellBlocks, z + 0.5 * Config.CellBlocks, hours);
        if (centre.EverydayWaveHeight <= 0)
        {
            var (everydayHeight, everydayPeriod) = Model.EverydayWavesIn(x, z, Config.CellBlocks, hours);
            centre = centre with { EverydayWaveHeight = everydayHeight, EverydayWavePeriod = everydayPeriod };
        }
        if (centre.WaveHeight > 0) return centre;
        var (height, period) = CellSamples.Skip(1)
            .Select(at => Model.WavesAt(x + at.X * Config.CellBlocks, z + at.Z * Config.CellBlocks, hours))
            .FirstOrDefault(waves => waves.Height > 0);
        return height > 0 ? centre with { WaveHeight = height, WavePeriod = period } : centre;
    }

    private void Send()
    {
        using var _ = sea.Budget.Measure();
        var players = sapi.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(player => player.Entity != null).ToArray();
        var wanted = players.SelectMany(player => Around(player)).ToHashSet();
        foreach (var gone in sent.Keys.Where(region => !wanted.Contains(region)).ToArray()) sent.Remove(gone);

        foreach (var (built, done) in building.Where(entry => entry.Value.IsCompleted).ToArray())
        {
            building.Remove(built);
            if (done.IsFaulted) sea.Logs().Error(done.Exception!);
            else if (!forgetting) Deliver(done.Result, players);
        }
        if (farBuilding is { IsCompleted: true } farDone)
        {
            farBuilding = null;
            if (farDone.IsFaulted) sea.Logs().Error(farDone.Exception!);
            else if (!forgetting) foreach (var field in farDone.Result) DeliverFar(field, players);
        }
        if (forgetting)
        {
            if (building.Count > 0 || farBuilding != null) return;
            Model.Forget();
            forgetting = false;
        }
        SendFarSky(players);

        var due = DateTime.UtcNow - TimeSpan.FromSeconds(Config.UpdateSeconds);
        var next = wanted.Where(region => !building.ContainsKey(region) && (!sent.TryGetValue(region, out var at) || at < due))
            .Where(region => sapi.WorldManager.GetMapRegion(region.X, region.Z) != null)
            .OrderBy(region => sent.GetValueOrDefault(region))
            .Take(Config.Builders - building.Count);
        foreach (var region in next)
        {
            sent[region] = DateTime.UtcNow;
            building[region] = Task.Run(() => Snapshot(region.X, region.Z));
        }
    }

    /// <summary>The sky of the regions a player's clouds are drawn over that no snapshot covers, every <c>sky.farSkySeconds</c>.</summary>
    private void SendFarSky(IServerPlayer[] players)
    {
        if (farBuilding != null) return;
        var wanted = players.SelectMany(far.Drawn).Where(region => !Sent.CoversRegion(region.X, region.Z)).ToHashSet();
        foreach (var gone in farSent.Keys.Where(region => !wanted.Contains(region)).ToArray()) farSent.Remove(gone);
        var due = DateTime.UtcNow - TimeSpan.FromSeconds(sea.Config.Sky.FarSkySeconds);
        var next = wanted.Where(region => !farSent.TryGetValue(region, out var at) || at < due).ToArray();
        if (next.Length == 0) return;
        foreach (var region in next) farSent[region] = DateTime.UtcNow;
        var hours = sea.Clock.Hours;
        farBuilding = Task.Run(() =>
        {
            var started = DateTime.UtcNow;
            var fields = next.Select(region => far.Field(region.X, region.Z, hours)).ToArray();
            sea.Log("far sky of {0} regions at hour {1:F2}: {2:F0} ms", fields.Length, hours, (DateTime.UtcNow - started).TotalMilliseconds);
            return fields;
        });
    }

    private void DeliverFar(SkyField field, IServerPlayer[] players)
    {
        var near = players.Where(player => far.Drawn(player).Contains((field.RegionX, field.RegionZ))).ToArray();
        if (near.Length > 0) channel.SendPacket(field, near);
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
