using Vintagestory.API.Common;

namespace RoughSeas.Logging;

public static class ModLogs
{
    public static ModLog Logs(this ModSystem system) => LoggingModSystem.Of(system.Mod);
}
