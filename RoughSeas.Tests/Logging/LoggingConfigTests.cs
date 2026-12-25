using Newtonsoft.Json;
using RoughSeas.Logging;
using Vintagestory.API.Common;

namespace RoughSeas.Tests.Logging;

public class LoggingConfigTests
{
    [Fact]
    public void ReadsTheLevelByName()
    {
        Assert.Equal(EnumLogType.Debug, JsonConvert.DeserializeObject<LoggingConfig>("""{ "LogLevel": "Debug" }""")!.LogLevel);
    }

    [Fact]
    public void WritesItsDefaultLevelByName()
    {
        Assert.Contains("\"LogLevel\": \"Warning\"", JsonConvert.SerializeObject(new LoggingConfig(), Formatting.Indented));
    }
}
