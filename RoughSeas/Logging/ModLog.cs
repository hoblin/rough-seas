using System.Globalization;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace RoughSeas.Logging;

public class ModLog(ILogger game, EnumLogType level) : LoggerBase
{
    public void Decision(string tag, string format, params object[] args)
    {
        if (Writes(EnumLogType.Debug)) Debug("[{0}] {1}", tag, string.Format(CultureInfo.InvariantCulture, format, args));
    }

    public void Decision(string tag, Entity entity, string format, params object[] args)
    {
        if (Writes(EnumLogType.Debug))
            Decision(tag, "{0} {1} at {2} {3}: {4}", entity.Code, entity.EntityId, (int)entity.Pos.X, (int)entity.Pos.Z,
                string.Format(CultureInfo.InvariantCulture, format, args));
    }

    protected override void LogImpl(EnumLogType logType, string format, params object[] args)
    {
        if (Writes(logType)) game.Log(logType == EnumLogType.Debug ? EnumLogType.VerboseDebug : logType, format, args);
    }

    private bool Writes(EnumLogType logType) => logType >= level;
}
