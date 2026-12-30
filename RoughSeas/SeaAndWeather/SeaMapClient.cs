using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace RoughSeas.SeaAndWeather;

/// <summary>The sea map a client reads: the snapshots the server sends it, and those stored with the map regions it loads.</summary>
public class SeaMapClient(SeaWeatherSystem sea, ICoreClientAPI capi)
    : SeaMap(sea.Config, sea.Clock, () => capi.World.BlockAccessor.RegionSize, () => capi.InWorldEllapsedMilliseconds / 1000.0, () => sea.BlockMetres,
        () => capi.World.Calendar?.HoursPerDay ?? 24)
{
    public void Start()
    {
        capi.Network.GetChannel(SeaWeatherSystem.Channel).SetMessageHandler<SeaMapSnapshot>(Receive).SetMessageHandler<SkyField>(Receive);
        capi.Event.MapRegionLoaded += (_, region) => Restore(region, sea);
        capi.Event.MapRegionUnloaded += (coord, _) => Forget(coord.X, coord.Y);
    }
}
