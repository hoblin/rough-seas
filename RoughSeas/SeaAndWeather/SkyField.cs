using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProtoBuf;
using RoughSeas.Logging;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// The large weather's cloud and the wind it drifts with over a map region the sea map's snapshots don't reach, on a grid
/// as fine as the cloud is worked out on: the sky out to the horizon a player's clouds are drawn to.
/// </summary>
[ProtoContract(SkipConstructor = true)]
public class SkyField
{
    public const int CurrentVersion = 1;

    private static readonly (Func<SeaSample, double> Read, double Scale)[] Fields =
    [
        (sample => sample.WindX, 100),
        (sample => sample.WindZ, 100),
        (sample => sample.Clouds.LayerCover, 10000),
        (sample => sample.Clouds.LayerOpticalDepth, 10),
        (sample => sample.Clouds.CumulusCover, 10000),
        (sample => sample.Clouds.CumulusOpticalDepth, 10),
        (sample => sample.Clouds.CumulusMetres, 1)
    ];

    [ProtoMember(1)] public int Version = CurrentVersion;
    [ProtoMember(2)] public int RegionX;
    [ProtoMember(3)] public int RegionZ;
    [ProtoMember(4)] public double TotalHours;
    [ProtoMember(5)] public int NodesPerSide;
    [ProtoMember(6)] public byte[] Nodes = [];

    public static SkyField Of(int regionX, int regionZ, double totalHours, int nodesPerSide, SeaSample[] nodes)
    {
        var bytes = new byte[nodes.Length * Fields.Length * sizeof(short)];
        for (var i = 0; i < nodes.Length; i++)
        for (var field = 0; field < Fields.Length; field++)
        {
            var stored = Math.Clamp(Math.Round(Fields[field].Read(nodes[i]) * Fields[field].Scale), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan((i * Fields.Length + field) * sizeof(short)), (short)stored);
        }
        return new SkyField { RegionX = regionX, RegionZ = regionZ, TotalHours = totalHours, NodesPerSide = nodesPerSide, Nodes = bytes };
    }

    /// <summary>Its nodes as samples of the large weather holding only the wind and the cloud.</summary>
    public SeaSample[] Samples()
    {
        var samples = new SeaSample[NodesPerSide * NodesPerSide];
        double Value(int node, int field) =>
            BinaryPrimitives.ReadInt16LittleEndian(Nodes.AsSpan((node * Fields.Length + field) * sizeof(short))) / Fields[field].Scale;
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = new SeaSample(Value(i, 0), Value(i, 1), 0, 0, 0, 0, 0, 0, 0,
                Clouds: new CloudCover(Value(i, 2), Value(i, 3), Value(i, 4), Value(i, 5), Value(i, 6)));
        }
        return samples;
    }
}

/// <summary>
/// Sends each player the sky beyond the regions its sea map's snapshots cover, out to where its clouds are drawn, so the
/// horizon is the weather's too and every player who looks at one part of the sky sees it the same.
/// </summary>
public class SkyFieldServer(SeaWeatherSystem sea, ICoreServerAPI sapi)
{
    private const int TickMilliseconds = 1000;

    /// <summary>Vanilla's cloud tiles, 50 blocks, laid out 8 view distances over 50 across, at least 20 and at most 200 (CloudRendererMap.InitCloudTiles).</summary>
    private const double TilesPerViewDistance = 8.0 / SkyLook.TileBlocks;
    private const int FewestTiles = 20, MostTiles = 200;

    private readonly Dictionary<(int X, int Z), DateTime> sent = [];
    private Task<SkyField[]>? building;

    private int RegionSize => sapi.WorldManager.RegionSize;

    public void Start() => sapi.Event.RegisterGameTickListener(_ => Send(), TickMilliseconds);

    public SkyField Field(int regionX, int regionZ, double hours)
    {
        var side = RegionSize / sea.Model.Weather.CloudNodeBlocks;
        var nodes = new SeaSample[side * side];
        for (var nodeZ = 0; nodeZ < side; nodeZ++)
        for (var nodeX = 0; nodeX < side; nodeX++)
        {
            var (x, z) = ((regionX * side + nodeX + 0.5) * sea.Model.Weather.CloudNodeBlocks, (regionZ * side + nodeZ + 0.5) * sea.Model.Weather.CloudNodeBlocks);
            var wind = sea.Model.Weather.LargeWind(x, z, hours);
            nodes[nodeZ * side + nodeX] = new SeaSample(wind.X, wind.Z, 0, 0, 0, 0, 0, 0, 0, Clouds: sea.Model.Weather.CloudsAt(x, z, hours));
        }
        return SkyField.Of(regionX, regionZ, hours, side, nodes);
    }

    private void Send()
    {
        var players = sapi.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(player => player.Entity != null).ToArray();
        if (building is { IsCompleted: true } done)
        {
            building = null;
            if (done.IsFaulted) sea.Logs().Error(done.Exception!);
            else foreach (var field in done.Result) Deliver(field, players);
        }
        if (building != null) return;
        var due = DateTime.UtcNow - TimeSpan.FromSeconds(sea.Config.Sky.FarSkySeconds);
        var wanted = players.SelectMany(Beyond).ToHashSet();
        foreach (var gone in sent.Keys.Where(region => !wanted.Contains(region)).ToArray()) sent.Remove(gone);
        var next = wanted.Where(region => !sent.TryGetValue(region, out var at) || at < due).ToArray();
        if (next.Length == 0) return;
        foreach (var region in next) sent[region] = DateTime.UtcNow;
        var hours = sea.Clock.Hours;
        building = Task.Run(() =>
        {
            var started = DateTime.UtcNow;
            var fields = next.Select(region => Field(region.X, region.Z, hours)).ToArray();
            sea.Log("far sky of {0} regions at hour {1:F2}: {2:F0} ms", fields.Length, hours, (DateTime.UtcNow - started).TotalMilliseconds);
            return fields;
        });
    }

    private void Deliver(SkyField field, IServerPlayer[] players)
    {
        var near = players.Where(player => Beyond(player).Contains((field.RegionX, field.RegionZ))).ToArray();
        if (near.Length > 0) sapi.Network.GetChannel(SeaWeatherSystem.Channel).SendPacket(field, near);
    }

    /// <summary>The regions a player's clouds are drawn over that its snapshots, the 3×3 round its own region, leave out.</summary>
    private IEnumerable<(int X, int Z)> Beyond(IServerPlayer player)
    {
        var tiles = GameMath.Clamp(TilesPerViewDistance * player.WorldData.DesiredViewDistance, FewestTiles, MostTiles);
        var reach = (int)Math.Ceiling(tiles * SkyLook.TileBlocks / 2 / RegionSize) + 1;
        var (regionX, regionZ) = ((int)player.Entity.Pos.X / RegionSize, (int)player.Entity.Pos.Z / RegionSize);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (Math.Abs(dx) > 1 || Math.Abs(dz) > 1) yield return (regionX + dx, regionZ + dz);
        }
    }
}
