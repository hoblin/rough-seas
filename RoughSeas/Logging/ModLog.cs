using Vintagestory.API.Common;

namespace RoughSeas.Logging;

public class ModLog(ILogger game, EnumLogType level) : LoggerBase
{
    protected override void LogImpl(EnumLogType logType, string format, params object[] args)
    {
        if (logType < level) return;
        game.Log(logType == EnumLogType.Debug ? EnumLogType.VerboseDebug : logType, format, args);
    }
}
