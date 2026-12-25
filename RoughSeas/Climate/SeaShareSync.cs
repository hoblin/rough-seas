using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProtoBuf;
using RoughSeas.Logging;
using Vintagestory.API.Client;
using Vintagestory.API.Server;

namespace RoughSeas.Climate;

[ProtoContract(SkipConstructor = true)]
public class SeaSharePacket
{
    public const int CurrentVersion = 2;

    [ProtoMember(1)] public int Version = CurrentVersion;
    [ProtoMember(2)] public int CellBlocks;
    [ProtoMember(3)] public int CellX;
    [ProtoMember(4)] public int CellZ;
    [ProtoMember(5)] public int Side;
    [ProtoMember(6)] public float[] Values = [];
}

/// <summary>
/// The server's side of the static map near its players: it learns the ocean calibration from the built world round them,
/// and sends each the share of sea of the cells round it, again on a new cell, a new calibration or a new connection.
/// </summary>
public class ClimateServer(ClimateModSystem climate, ICoreServerAPI sapi)
{
    private const int CalibrationStep = 32;

    private readonly Dictionary<string, (int X, int Z, int Calibration)> sent = [];
    private readonly HashSet<string> pending = [];

    public void Start()
    {
        sapi.Event.RegisterGameTickListener(_ => Tick(), (int)(climate.Config.Map.SyncSeconds * 1000));
        sapi.Event.PlayerDisconnect += player => sent.Remove(player.PlayerUID);
    }

    private void Tick()
    {
        foreach (var player in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>())
        {
            if (player.Entity is not { } entity || player.ConnectionState != EnumClientState.Playing) continue;
            Calibrate(entity.Pos.X, entity.Pos.Z);
            var calibration = climate.Calibration.SeaFrom;
            var (cellX, cellZ) = climate.Map.Static.CellOf(entity.Pos.X, entity.Pos.Z);
            var key = (cellX, cellZ, calibration);
            if (sent.TryGetValue(player.PlayerUID, out var last) && last == key || !pending.Add(player.PlayerUID)) continue;
            Task.Run(() => Around(cellX, cellZ)).ContinueWith(done => sapi.Event.EnqueueMainThreadTask(() =>
            {
                pending.Remove(player.PlayerUID);
                if (done.IsFaulted)
                {
                    climate.Logs().Error(done.Exception!);
                    return;
                }
                if (climate.Calibration.SeaFrom != calibration) return;
                sent[player.PlayerUID] = key;
                climate.Channel(sapi).SendPacket(done.Result, player);
            }, "roughseas:seashares"));
        }
    }

    private void Calibrate(double x, double z)
    {
        if (climate.Calibration.Settled) return;
        var reach = sapi.WorldManager.RegionSize;
        var (fromX, fromZ) = ((int)(x - reach) / CalibrationStep * CalibrationStep, (int)(z - reach) / CalibrationStep * CalibrationStep);
        for (var columnZ = fromZ; columnZ <= z + reach; columnZ += CalibrationStep)
        for (var columnX = fromX; columnX <= x + reach; columnX += CalibrationStep)
        {
            climate.Calibrate(sapi, columnX + CalibrationStep / 2, columnZ + CalibrationStep / 2);
        }
    }

    private SeaSharePacket Around(int cellX, int cellZ)
    {
        var map = climate.Map.Static;
        var radius = climate.Config.Map.SyncRadiusCells;
        var side = 2 * radius + 1;
        var values = new float[side * side];
        for (var z = 0; z < side; z++)
        for (var x = 0; x < side; x++)
        {
            values[z * side + x] = (float)map.SeaShare(cellX - radius + x, cellZ - radius + z);
        }
        climate.Log("shares of sea sent round cell {0} {1}: {2:0.00} to {3:0.00}", cellX, cellZ, values.Min(), values.Max());
        return new SeaSharePacket { CellBlocks = map.CellBlocks, CellX = cellX - radius, CellZ = cellZ - radius, Side = side, Values = values };
    }
}

/// <summary>The cells' shares of sea a client holds, from the server, laid between their middles as the server lays them.</summary>
public class SeaShareClient(ICoreClientAPI capi)
{
    private const int CacheLimit = 4096;

    private readonly ConcurrentDictionary<(int X, int Z), double> cells = new(Environment.ProcessorCount, 0);
    private int cellBlocks;

    public void Start() => capi.Network.GetChannel(ClimateModSystem.ChannelName).SetMessageHandler<SeaSharePacket>(Received);

    public double? At(double x, double z)
    {
        if (cellBlocks == 0) return null;
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        if (!cells.TryGetValue((westX, northZ), out var northWest) || !cells.TryGetValue((westX + 1, northZ), out var northEast)
            || !cells.TryGetValue((westX, northZ + 1), out var southWest) || !cells.TryGetValue((westX + 1, northZ + 1), out var southEast)) return null;
        var (east, south) = (cellX - westX, cellZ - northZ);
        return (northWest * (1 - east) + northEast * east) * (1 - south) + (southWest * (1 - east) + southEast * east) * south;
    }

    private void Received(SeaSharePacket packet)
    {
        if (packet.Version != SeaSharePacket.CurrentVersion) return;
        if (packet.CellBlocks != cellBlocks || cells.Count > CacheLimit) cells.Clear();
        cellBlocks = packet.CellBlocks;
        for (var i = 0; i < packet.Values.Length; i++)
        {
            cells[(packet.CellX + i % packet.Side, packet.CellZ + i / packet.Side)] = packet.Values[i];
        }
    }
}
