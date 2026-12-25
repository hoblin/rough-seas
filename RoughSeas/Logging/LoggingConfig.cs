using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Vintagestory.API.Common;

namespace RoughSeas.Logging;

public class LoggingConfig
{
    [JsonConverter(typeof(StringEnumConverter))]
    public EnumLogType LogLevel { get; set; } = EnumLogType.Warning;
}
