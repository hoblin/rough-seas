using RoughSeas.Logging;
using Vintagestory.API.Common;

namespace RoughSeas.Tests.Logging;

public class ModLogTests
{
    private readonly RecordingLogger game = new();

    [Fact]
    public void WritesOnlyWarningsAndErrorsByDefault()
    {
        var log = new ModLog(game, new LoggingConfig().LogLevel);

        log.Debug("surf field");
        log.Notification("loaded");
        log.Warning("no breaking load");
        log.Error("shaders failed");

        Assert.Equal([(EnumLogType.Warning, "no breaking load"), (EnumLogType.Error, "shaders failed")], game.Lines);
    }

    [Fact]
    public void WritesADebugLineToTheGamesDebugLogAlone()
    {
        new ModLog(game, EnumLogType.Debug).Debug("surf field at {0}", 512);

        Assert.Equal((EnumLogType.VerboseDebug, "surf field at 512"), Assert.Single(game.Lines));
    }

    [Fact]
    public void WritesFromTheLevelItIsSet()
    {
        var log = new ModLog(game, EnumLogType.Notification);

        log.Debug("surf field");
        log.Notification("loaded");

        Assert.Equal((EnumLogType.Notification, "loaded"), Assert.Single(game.Lines));
    }
}
