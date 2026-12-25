using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProtoBuf;
using RoughSeas.Logging;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RoughSeas.Climate;

[ProtoContract(SkipConstructor = true)]
public class MaritimePacket
{
    public const int CurrentVersion = 1;

    [ProtoMember(1)] public int Version = CurrentVersion;
    [ProtoMember(2)] public int CellBlocks;
    [ProtoMember(3)] public int CellX;
    [ProtoMember(4)] public int CellZ;
    [ProtoMember(5)] public int Side;
    [ProtoMember(6)] public float[] Values = [];
}

public class MaritimeServer(ClimateModSystem climate, ICoreServerAPI sapi)
{
    private readonly Dictionary<string, (int X, int Z)> sent = [];
    private readonly HashSet<string> pending = [];

    public void Start()
    {
        sapi.Event.RegisterGameTickListener(_ => Tick(), (int)(climate.Config.Map.SyncSeconds * 1000));
        sapi.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () => Warm("the spawn", sapi.World.DefaultSpawnPosition.XYZ));
        sapi.Event.PlayerJoin += player => Task.Run(() => Warm(player.PlayerName, player.Entity.Pos.XYZ))
            .ContinueWith(done => climate.Logs().Error(done.Exception!), TaskContinuationOptions.OnlyOnFaulted);
    }

    private void Warm(string around, Vec3d position)
    {
        var radius = climate.Config.Map.WarmBlocks;
        var started = DateTime.UtcNow;
        climate.Map.Static.Warm(position.X, position.Z, radius);
        climate.Log("the sea's air worked out {0} blocks round {1} in {2:0.0} s", radius, around, (DateTime.UtcNow - started).TotalSeconds);
    }

    public void Resend() => sent.Clear();

    private void Tick()
    {
        var map = climate.Map.Static;
        foreach (var player in sapi.World.AllOnlinePlayers.OfType<IServerPlayer>())
        {
            if (player.Entity is not { } entity || player.ConnectionState != EnumClientState.Playing) continue;
            var cell = map.CellOf(entity.Pos.X, entity.Pos.Z);
            if (sent.TryGetValue(player.PlayerUID, out var last) && last == cell || !pending.Add(player.PlayerUID)) continue;
            Task.Run(() => Around(cell)).ContinueWith(done => sapi.Event.EnqueueMainThreadTask(() =>
            {
                pending.Remove(player.PlayerUID);
                if (done.IsFaulted)
                {
                    climate.Logs().Error(done.Exception!);
                    return;
                }
                sent[player.PlayerUID] = cell;
                climate.Channel(sapi).SendPacket(done.Result, player);
            }, "roughseas:maritime"));
        }
    }

    private MaritimePacket Around((int X, int Z) cell)
    {
        var map = climate.Map.Static;
        var radius = climate.Config.Map.SyncRadiusCells;
        var side = 2 * radius + 1;
        var values = new float[side * side];
        for (var z = 0; z < side; z++)
        for (var x = 0; x < side; x++)
        {
            values[z * side + x] = (float)map.Maritime(cell.X - radius + x, cell.Z - radius + z);
        }
        climate.Log("sea's reach sent round cell {0} {1}: {2:0.00} to {3:0.00}", cell.X, cell.Z, values.Min(), values.Max());
        return new MaritimePacket { CellBlocks = map.CellBlocks, CellX = cell.X - radius, CellZ = cell.Z - radius, Side = side, Values = values };
    }
}

public class MaritimeClient(ICoreClientAPI capi)
{
    private const int CacheLimit = 4096;

    private readonly ConcurrentDictionary<(int X, int Z), double> cells = new(Environment.ProcessorCount, 0);
    private int cellBlocks;

    public void Start() => capi.Network.GetChannel(ClimateModSystem.ChannelName).SetMessageHandler<MaritimePacket>(Received);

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

    private void Received(MaritimePacket packet)
    {
        if (packet.Version != MaritimePacket.CurrentVersion) return;
        if (packet.CellBlocks != cellBlocks || cells.Count > CacheLimit) cells.Clear();
        cellBlocks = packet.CellBlocks;
        for (var i = 0; i < packet.Values.Length; i++)
        {
            cells[(packet.CellX + i % packet.Side, packet.CellZ + i / packet.Side)] = packet.Values[i];
        }
    }
}
