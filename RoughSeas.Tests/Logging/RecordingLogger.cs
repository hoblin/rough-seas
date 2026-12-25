using Vintagestory.API.Common;

namespace RoughSeas.Tests.Logging;

internal class RecordingLogger : LoggerBase
{
    public List<(EnumLogType Type, string Text)> Lines { get; } = [];

    protected override void LogImpl(EnumLogType logType, string format, params object[] args) =>
        Lines.Add((logType, string.Format(format, args)));
}
