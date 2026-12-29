using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace AgentBridge;

/// <summary>Writes into the client's log when rain starts and stops over the player, by the weather the game itself shows there, with our mod or without.</summary>
public class RainLog(ICoreClientAPI capi, ILogger logger)
{
    private const int TickMilliseconds = 50;

    private double? startedHours;
    private float heaviest;

    public void Start()
    {
        var weather = capi.ModLoader.GetModSystem<WeatherSystemClient>();
        capi.Event.RegisterGameTickListener(_ => Read(weather.GetPrecipitation(capi.World.Player.Entity.Pos.XYZ)), TickMilliseconds);
    }

    private void Read(float rain)
    {
        var hours = capi.World.Calendar.TotalHours;
        if (rain > 0) heaviest = Math.Max(heaviest, rain);
        if (rain > 0 == startedHours.HasValue) return;
        if (rain > 0) logger.Debug("[rain] started at hour {0:F2}, {1}", hours, capi.World.Calendar.PrettyDate());
        else logger.Debug("[rain] stopped at hour {0:F2}, {1}, after {2:F2} h, {3:F2} at its heaviest", hours, capi.World.Calendar.PrettyDate(), hours - startedHours, heaviest);
        (startedHours, heaviest) = rain > 0 ? (hours, rain) : (null, 0);
    }
}
