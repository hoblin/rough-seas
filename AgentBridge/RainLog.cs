using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace AgentBridge;

/// <summary>Writes the rain vanilla has at a place into the server's log every so many game hours, however fast the time runs, with our mod or without.</summary>
public class RainLog(ICoreServerAPI sapi, ILogger logger)
{
    private const int TickMilliseconds = 50;

    private long listener;

    public void Start(Vec3d pos, double everyHours)
    {
        Stop();
        var weather = sapi.ModLoader.GetModSystem<WeatherSystemServer>();
        var next = sapi.World.Calendar.TotalHours;
        listener = sapi.Event.RegisterGameTickListener(_ =>
        {
            var hours = sapi.World.Calendar.TotalHours;
            if (hours < next) return;
            next = hours + everyHours;
            logger.Debug("[bridge] rain at hour {0:F2}, {1}: {2:F3}", hours, sapi.World.Calendar.PrettyDate(), weather.GetPrecipitation(pos));
        }, TickMilliseconds);
    }

    public void Stop()
    {
        if (listener != 0) sapi.Event.UnregisterGameTickListener(listener);
        listener = 0;
    }
}
