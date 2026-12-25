using System.Globalization;
using RoughSeas.Logging;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace RoughSeas.Tests.Logging;

public class ModLogTests
{
    private readonly RecordingLogger game = new();

    private ModLog Everything => new(game, EnumLogType.Debug);

    [Fact]
    public void WritesOnlyWarningsAndErrorsByDefault()
    {
        var log = new ModLog(game, new LoggingConfig().LogLevel);

        log.Decision("storms", "surf field at {0}", 512);
        log.Notification("loaded");
        log.Warning("no breaking load");
        log.Error("shaders failed");

        Assert.Equal([(EnumLogType.Warning, "no breaking load"), (EnumLogType.Error, "shaders failed")], game.Lines);
    }

    [Fact]
    public void WritesFromTheLevelItIsSet()
    {
        var log = new ModLog(game, EnumLogType.Notification);

        log.Decision("storms", "surf field");
        log.Notification("loaded");

        Assert.Equal((EnumLogType.Notification, "loaded"), Assert.Single(game.Lines));
    }

    [Fact]
    public void WritesADecisionToTheGamesDebugLogAloneTaggedWithItsModule()
    {
        Everything.Decision("storms", "surf field at {0} {1}", 512, -64);

        Assert.Equal((EnumLogType.VerboseDebug, "[storms] surf field at 512 -64"), Assert.Single(game.Lines));
    }

    [Fact]
    public void WritesNumbersTheSameInEveryLocale()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
        try
        {
            Everything.Decision("wind", "{0} m/s", 1.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.Equal("[wind] 1.5 m/s", Assert.Single(game.Lines).Text);
    }

    [Fact]
    public void KeepsBracesInWhatItLogs()
    {
        Everything.Decision("person", "{0} carries {1}", "{Ahab}", "a harpoon");

        Assert.Equal("[person] {Ahab} carries a harpoon", Assert.Single(game.Lines).Text);
    }

    [Fact]
    public void NamesTheEntityADecisionIsAbout()
    {
        var vessel = new EntityAgent { EntityId = 42, Code = new AssetLocation("roughseas:dugout-oak") };
        vessel.Pos.SetPos(512.7, 110, -64.2);

        Everything.Decision("cargo", vessel, "{0} piles", 3);

        Assert.Equal("[cargo] roughseas:dugout-oak 42 at 512 -64: 3 piles", Assert.Single(game.Lines).Text);
    }
}
