using System;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;

namespace RoughSeas.Logging;

public class LoggingModSystem : ModSystem
{
    public const string ConfigFile = "roughseas.json";

    private static readonly ConditionalWeakTable<Mod, ModLog> Logs = new();

    public override double ExecuteOrder() => 0;

    internal static ModLog Of(Mod mod) =>
        Logs.TryGetValue(mod, out var log) ? log : throw new InvalidOperationException($"{mod.Info.ModID} logs only once {nameof(LoggingModSystem)} has started");

    public override void StartPre(ICoreAPI api)
    {
        var log = new ModLog(Mod.Logger, Config(api).LogLevel);
        Logs.AddOrUpdate(Mod, log);
        log.Notification("Rough Seas {0} loaded on {1}", Mod.Info.Version, api.Side);
    }

    private LoggingConfig Config(ICoreAPI api)
    {
        try
        {
            if (api.LoadModConfig<LoggingConfig>(ConfigFile) is { } config) return config;
            var defaults = new LoggingConfig();
            api.StoreModConfig(defaults, ConfigFile);
            return defaults;
        }
        catch (Exception e)
        {
            Mod.Logger.Error("ModConfig/{0} can't be read or written, so Rough Seas writes only its warnings and errors: {1}", ConfigFile, e.Message);
            return new LoggingConfig();
        }
    }
}
