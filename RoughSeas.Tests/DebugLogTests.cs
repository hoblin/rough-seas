using System.Globalization;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace RoughSeas.Tests;

public class DebugLogTests
{
    private readonly RecordingLogger logger = new();

    [Fact]
    public void WritesADecisionToTheDebugLogAlone()
    {
        logger.Decision("storms", "surf field at {0} {1}", 512, -64);

        Assert.Equal((EnumLogType.VerboseDebug, "[storms] surf field at 512 -64"), Assert.Single(logger.Lines));
    }

    [Fact]
    public void WritesNumbersTheSameInEveryLocale()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
        try
        {
            logger.Decision("wind", "{0} m/s", 1.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.Equal("[wind] 1.5 m/s", Assert.Single(logger.Lines).Text);
    }

    [Fact]
    public void KeepsBracesInWhatItLogs()
    {
        logger.Decision("person", "{0} carries {1}", "{Ahab}", "a harpoon");

        Assert.Equal("[person] {Ahab} carries a harpoon", Assert.Single(logger.Lines).Text);
    }

    [Fact]
    public void NamesTheEntityADecisionIsAbout()
    {
        var vessel = new EntityAgent { EntityId = 42, Code = new AssetLocation("roughseas:dugout-oak") };
        vessel.Pos.SetPos(512.7, 110, -64.2);

        logger.Decision("cargo", vessel, "{0} piles", 3);

        Assert.Equal("[cargo] roughseas:dugout-oak 42 at 512 -64: 3 piles", Assert.Single(logger.Lines).Text);
    }

    private class RecordingLogger : LoggerBase
    {
        public List<(EnumLogType Type, string Text)> Lines { get; } = [];

        protected override void LogImpl(EnumLogType logType, string format, params object[] args) =>
            Lines.Add((logType, string.Format(format, args)));
    }
}
