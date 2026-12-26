using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using RoughSeas.Logging;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RoughSeas.Climate;

public static class ClimateCommands
{
    private const int MonthsPerYear = 12;
    private const int DefaultPictureRadius = 40000;
    private const double DiurnalMeanHour = 10;
    private const string AllLayers = "all";

    public static void Register(ClimateModSystem climate, ICoreServerAPI sapi)
    {
        var parsers = sapi.ChatCommands.Parsers;
        sapi.ChatCommands.Create("climate")
            .WithDescription("Rough Seas: the climate's static map")
            .RequiresPrivilege(Privilege.controlserver)
            .BeginSubCommand("here")
                .WithDescription("The climate's cell here, and its temperatures month by month: the land's, the sea's, the air's and the game's")
                .WithArgs(parsers.OptionalWorldPosition("position"))
                .HandleWith(args => TextCommandResult.Success(Here(climate, sapi, (Vec3d)args[0])))
            .EndSubCommand()
            .BeginSubCommand("draw")
                .WithDescription("Draws the map round a place as a picture, a pixel square for each cell: temperature, season, sea, wetness, height or all")
                .WithArgs(parsers.OptionalWord("layer"), parsers.OptionalIntRange("month", 1, MonthsPerYear), parsers.OptionalInt("radius", DefaultPictureRadius),
                    parsers.OptionalWorldPosition("position"))
                .HandleWith(args => Later(climate, sapi, args, () => Draw(climate, sapi, (string?)args[0] ?? AllLayers, (int)args[1], (int)args[2], (Vec3d)args[3])))
            .EndSubCommand()
            .BeginSubCommand("ground")
                .WithDescription("The landform's estimate of the ground's height in the cells near a place, beside the built terrain's where it is loaded")
                .WithArgs(parsers.OptionalWorldPosition("position"))
                .HandleWith(args => Later(climate, sapi, args, () => Ground(climate, sapi, (Vec3d)args[0])))
            .EndSubCommand();
    }

    public static void Register(ClimateModSystem climate, ICoreClientAPI capi)
    {
        capi.ChatCommands.Create("climate")
            .WithDescription("Rough Seas: the climate here as this client reads it from the server's map")
            .HandleWith(_ =>
            {
                var pos = capi.World.Player.Entity.Pos.AsBlockPos;
                var seaShare = climate.SeaShareAt(pos.X, pos.Z);
                var now = capi.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.NowValues)?.Temperature;
                return TextCommandResult.Success($"sea {seaShare:0.000} here, the air {now:0.0} °C now at {pos.Y}");
            });
    }

    private static string Here(ClimateModSystem climate, ICoreServerAPI sapi, Vec3d position)
    {
        var map = climate.Map;
        var cell = map.Static.CellAt(position.X, position.Z);
        var calendar = sapi.World.Calendar;
        var seaShare = map.Static.SeaShareAt(position.X, position.Z);
        var report = new StringBuilder()
            .Append($"cell {cell.X} {cell.Z}: latitude {cell.Latitude * 90:0.0}°, yearly mean {cell.Celsius:0.0} °C at sea level, wetness {cell.Wetness:0.00}, ")
            .Append($"sea {cell.SeaShare:0.00} (here {seaShare:0.00}), ground {cell.GroundBlocks:0} blocks above the sea");
        report.Append("\nmonth: land / sea / air swing, the sea's surface by its season before a current and the freezing point, the air in play here at sea level and vanilla's without our season");
        var seasons = map.Seasons;
        var latitude = calendar.OnGetLatitude(position.Z);
        var pos = new BlockPos((int)position.X, sapi.World.SeaLevel, (int)position.Z, Dimensions.NormalWorld);
        for (var month = 1; month <= MonthsPerYear; month++)
        {
            var yearRel = YearRel(month);
            var days = yearRel * calendar.DaysPerYear + DiurnalMeanHour / calendar.HoursPerDay;
            var game = sapi.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, days)?.Temperature;
            var land = seasons.Land(latitude, yearRel, map.SeasonOverride);
            var vanilla = game - seasons.Correction(latitude, yearRel, map.SeasonOverride, seaShare);
            report.Append($"\n{month,2}: {land,6:0.0} / {seasons.Sea(latitude, yearRel, map.SeasonOverride),6:0.0} / {seasons.Air(latitude, yearRel, map.SeasonOverride, seaShare),6:0.0}")
                .Append($", sea surface {map.SeaSurfaceCelsius(position.X, position.Z, days),5:0.0}, air {game,5:0.0} °C, vanilla's {vanilla,5:0.0}");
        }
        return report.ToString();
    }

    private static string Draw(ClimateModSystem climate, ICoreServerAPI sapi, string layerCode, int month, int radius, Vec3d position)
    {
        var layers = layerCode == AllLayers ? PictureLayer.All : PictureLayer.All.Where(layer => layer.Code == layerCode).ToArray();
        if (layers.Length == 0) return $"No layer {layerCode}: {string.Join(", ", PictureLayer.All.Select(layer => layer.Code))} or {AllLayers}";
        var yearRel = month > 0 ? YearRel(month) : sapi.World.Calendar.YearRel;
        var monthName = month > 0 ? month.ToString("00") : "now";
        var folder = Path.Combine(GamePaths.DataPath, "RoughSeas", "climate");
        var picture = new ClimatePicture(climate.Map);
        var started = DateTime.UtcNow;
        var paths = layers.Select(layer => picture.Draw(layer, position.X, position.Z, radius, yearRel, month > 0 ? $"month {month}" : "now", folder,
            $"{layer.Code}-{monthName}-{(int)position.X}-{(int)position.Z}.png")).ToArray();
        climate.Log("drew {0} round {1:0} {2:0} for month {3}, {4} blocks round, in {5:0.0} s", string.Join(", ", layers.Select(layer => layer.Code)),
            position.X, position.Z, monthName, radius, (DateTime.UtcNow - started).TotalSeconds);
        return string.Join("\n", paths);
    }

    private static string Ground(ClimateModSystem climate, ICoreServerAPI sapi, Vec3d position)
    {
        var map = climate.Map.Static;
        var (centreX, centreZ) = map.CellOf(position.X, position.Z);
        var report = new StringBuilder("cell: the landform's estimate / the built terrain's mean, blocks above the sea, over the loaded columns");
        for (var cellZ = centreZ - 1; cellZ <= centreZ + 1; cellZ++)
        for (var cellX = centreX - 1; cellX <= centreX + 1; cellX++)
        {
            var (sum, columns) = Built(sapi, cellX * map.CellBlocks, cellZ * map.CellBlocks, map.CellBlocks);
            var built = columns > 0 ? $"{sum / columns:0} over {columns} columns" : "not built";
            report.Append($"\n{cellX} {cellZ}: {map.Cell(cellX, cellZ).GroundBlocks:0} / {built}");
        }
        return report.ToString();
    }

    private static (double Sum, int Columns) Built(ICoreServerAPI sapi, int x, int z, int blocks)
    {
        const int chunkSize = GlobalConstants.ChunkSize;
        var seaLevel = sapi.World.SeaLevel;
        double sum = 0;
        var columns = 0;
        for (var chunkZ = z / chunkSize; chunkZ < (z + blocks) / chunkSize; chunkZ++)
        for (var chunkX = x / chunkSize; chunkX < (x + blocks) / chunkSize; chunkX++)
        {
            if (sapi.WorldManager.GetMapChunk(chunkX, chunkZ)?.WorldGenTerrainHeightMap is not { Length: > 0 } heights) continue;
            sum += heights.Sum(height => Math.Max(0, height + 1 - seaLevel));
            columns += heights.Length;
        }
        return (sum, columns);
    }

    private static double YearRel(int month) => (month - 0.5) / MonthsPerYear;

    private static TextCommandResult Later(ClimateModSystem climate, ICoreServerAPI sapi, TextCommandCallingArgs args, Func<string> answer)
    {
        void Reply(string message, EnumChatType type)
        {
            if (args.Caller.Player is IServerPlayer player) player.SendMessage(args.Caller.FromChatGroupId, message, type);
            else sapi.Logger.Notification(message);
        }

        Task.Run(answer).ContinueWith(task => sapi.Event.EnqueueMainThreadTask(() =>
        {
            if (task.Exception is not { } error)
            {
                Reply(task.Result, EnumChatType.CommandSuccess);
                return;
            }
            climate.Logs().Error(error);
            Reply($"Failed: {error.InnerException?.Message}", EnumChatType.CommandError);
        }, "roughseas-climate-command"));
        return TextCommandResult.Deferred;
    }
}
