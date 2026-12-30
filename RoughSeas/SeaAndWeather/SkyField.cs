using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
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

/// <summary>The far sky a server sends: which regions a player's clouds are drawn over, and the sky of one.</summary>
public class FarSky(SeaWeatherSystem sea, ICoreServerAPI sapi)
{
    /// <summary>Vanilla's cloud tiles, 50 blocks, laid out 8 view distances over 50 across, at least 20 and at most 200 (CloudRendererMap.InitCloudTiles).</summary>
    private const double TilesPerViewDistance = 8.0 / SkyLook.TileBlocks;
    private const int FewestTilesAcross = 20, MostTilesAcross = 200;

    private int RegionSize => sapi.WorldManager.RegionSize;

    public SkyField Field(int regionX, int regionZ, double hours)
    {
        var weather = sea.Model.Weather;
        var side = RegionSize / weather.CloudNodeBlocks;
        var nodes = new SeaSample[side * side];
        for (var nodeZ = 0; nodeZ < side; nodeZ++)
        for (var nodeX = 0; nodeX < side; nodeX++)
        {
            var (x, z) = ((regionX * side + nodeX + 0.5) * weather.CloudNodeBlocks, (regionZ * side + nodeZ + 0.5) * weather.CloudNodeBlocks);
            var wind = weather.LargeWind(x, z, hours);
            nodes[nodeZ * side + nodeX] = new SeaSample(wind.X, wind.Z, 0, 0, 0, 0, 0, 0, 0, Clouds: weather.CloudsAt(x, z, hours));
        }
        return SkyField.Of(regionX, regionZ, hours, side, nodes);
    }

    /// <summary>The regions a player's clouds are drawn over.</summary>
    [ReliesOn("Vintagestory.GameContent.CloudRenderer", ".ctor", "lays its tiles out over 8 view distances")]
    [ReliesOn("Vintagestory.GameContent.CloudRenderer", "InitCloudTiles", "holds 20 to 200 tiles across")]
    [ReliesOn("FluffyClouds.CloudRendererMap", ".ctor", "lays its tiles out over 8 view distances")]
    [ReliesOn("FluffyClouds.CloudRendererMap", "InitCloudTiles", "holds 20 to 200 tiles across")]
    public IEnumerable<(int X, int Z)> Drawn(IServerPlayer player)
    {
        var tiles = GameMath.Clamp(TilesPerViewDistance * player.WorldData.DesiredViewDistance, FewestTilesAcross, MostTilesAcross);
        var reach = (int)Math.Ceiling(tiles * SkyLook.TileBlocks / 2 / RegionSize) + 1;
        var (regionX, regionZ) = ((int)player.Entity.Pos.X / RegionSize, (int)player.Entity.Pos.Z / RegionSize);
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            yield return (regionX + dx, regionZ + dz);
        }
    }
}
