using System.Globalization;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace RoughSeas.Logging;

public static class ModLogs
{
    public static ILogger Logs(this ModSystem system) => LoggingModSystem.Of(system.Mod);

    public static void Decision(this ILogger logger, string tag, string format, params object[] args) =>
        logger.Debug("[{0}] {1}", tag, string.Format(CultureInfo.InvariantCulture, format, args));

    public static void Decision(this ILogger logger, string tag, Entity entity, string format, params object[] args) =>
        logger.Decision(tag, "{0} {1} at {2} {3}: {4}", entity.Code, entity.EntityId, (int)entity.Pos.X, (int)entity.Pos.Z,
            string.Format(CultureInfo.InvariantCulture, format, args));
}
