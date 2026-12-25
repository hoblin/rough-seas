using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using RoughSeas.Logging;
using Vintagestory.API.Server;

namespace RoughSeas.Climate;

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
                if (climate.Calibration.SeaFrom != calibration || player.ConnectionState != EnumClientState.Playing) return;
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
