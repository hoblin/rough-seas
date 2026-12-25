using System;
using System.Collections.Concurrent;
using ProtoBuf;
using Vintagestory.API.Client;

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

/// <summary>The cells' shares of sea a client holds, from the server, laid between their middles as the server lays them.</summary>
public class SeaShareClient(ICoreClientAPI capi)
{
    private const int CacheLimit = 4096;

    private readonly ConcurrentDictionary<(int X, int Z), double> cells = new(Environment.ProcessorCount, 0);
    private int cellBlocks;

    public void Start() => capi.Network.GetChannel(ClimateModSystem.ChannelName).SetMessageHandler<SeaSharePacket>(Received);

    public double? At(double x, double z) =>
        cellBlocks == 0 ? null : CellBlend.At(x, z, cellBlocks, (cellX, cellZ) => cells.TryGetValue((cellX, cellZ), out var share) ? share : null);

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
