using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using RoughSeas.Logging;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace RoughSeas.SeaAndWeather;

public static class SeaWeatherCommands
{
    private const double DefaultStormRange = 10000;
    private const double DefaultCellRange = 1000;
    private const double DefaultForecastDays = 30;
    private const double DefaultForecastRange = 60000;
    private const int ForecastLength = 10;
    private const double DefaultPassingSize = 1000;
    private const string AnyType = "any";
    private static readonly string[] StormTypes = ["gale", "hurricane", AnyType];
    private const double PassStepHours = 0.25;
    private static readonly TextCommandResult NoDays = TextCommandResult.Error("Days must be more than 0");
    private const int ForecastBearings = 12;
    private static readonly double[] ForecastReaches = [0.08, 0.15, 0.25, 0.4, 0.6, 0.8];
    private const double DefaultFilmDays = 108;
    private const double DefaultSeriesDays = 10;
    private const double DefaultSeriesStepHours = 3;
    private const double DefaultFilmStepHours = 6;
    private const double DefaultCurrentRange = 4000;
    private const double MaxCurrentRange = 8000;
    private const double CurrentScanStep = 64;
    // Vanilla lifts rainfall by the sea and on high ground; 8 blocks above the sea it adds the least, 4 of 255, and the temperature reads 1.3 °C below the sea level's.
    private const int LiftlessBlocks = 8;

    public static void Register(SeaWeatherSystem sea, ICoreServerAPI sapi)
    {
        sapi.ChatCommands.Create("seas")
            .WithDescription("Rough Seas: the sea and weather on the server, from its map and its model")
            .RequiresPrivilege(Privilege.controlserver)
            .BeginSubCommand("here")
                .WithDescription("Wind, sea state and storm at your position")
                .RequiresPlayer()
                .HandleWith(args => TextCommandResult.Success(Here(sea, sapi, args.Caller.Pos)))
            .EndSubCommand()
            .BeginSubCommand("ocean")
                .WithDescription("The world's ocean map at your position, how the built world calibrates it, and the fetch upwind")
                .RequiresPlayer()
                .HandleWith(args => TextCommandResult.Success(sea.OceanReport(sapi, args.Caller.Pos.X, args.Caller.Pos.Z)))
            .EndSubCommand()
            .BeginSubCommand("storms")
                .WithDescription("The lows and highs alive within a range of you, nearest first")
                .RequiresPlayer()
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("range", DefaultStormRange))
                .HandleWith(args =>
                {
                    var (pos, range) = (args.Caller.Pos.Clone(), (double)args[0]);
                    return Later(sea, sapi, args, () => Storms(sea, sapi, pos, range));
                })
            .EndSubCommand()
            .BeginSubCommand("cells")
                .WithDescription("The showers, thunderstorms and squalls alive within a range of a position, nearest first, with each one's downpours, light rain, gust fronts and lightning")
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("range", DefaultCellRange),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (range, pos) = ((double)args[0], ((Vec3d)args[1]).Clone());
                    return Later(sea, sapi, args, () => Cells(sea, sapi, pos, range));
                })
            .EndSubCommand()
            .BeginSubCommand("food")
                .WithDescription("What a position offers a shower or a thunderstorm now: the surface air lifted through the column above it, the lift that may set it off, and how many storms an hour the air feeds")
                .WithArgs(sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var pos = ((Vec3d)args[0]).Clone();
                    return Later(sea, sapi, args, () => Food(sea, pos));
                })
            .EndSubCommand()
            .BeginSubCommand("forecast")
                .WithDescription("The strongest storms of a type, or of any, born within a range of a position over the coming days, with where and when each peaks; limit 0 lists them all")
                .RequiresPlayer()
                .WithArgs(sapi.ChatCommands.Parsers.Word("type", StormTypes),
                    sapi.ChatCommands.Parsers.OptionalDouble("days", DefaultForecastDays),
                    sapi.ChatCommands.Parsers.OptionalDouble("range", DefaultForecastRange),
                    sapi.ChatCommands.Parsers.OptionalInt("limit", ForecastLength),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (pos, code, days, range, limit) = (((Vec3d)args[4]).Clone(), TypeCode(args[0]), (double)args[1], (double)args[2], (int)args[3]);
                    return days > 0 ? Later(sea, sapi, args, () => Forecast(sea, sapi, pos, code, days, range, limit)) : NoDays;
                })
            .EndSubCommand()
            .BeginSubCommand("passing")
                .WithDescription("The storms of a type, or of any, that pass over a square of a size around a position over the coming days, in order of arrival, with how often they come and how long they stand over it; limit 0 lists them all")
                .RequiresPlayer()
                .WithArgs(sapi.ChatCommands.Parsers.Word("type", StormTypes),
                    sapi.ChatCommands.Parsers.OptionalDouble("days", DefaultForecastDays),
                    sapi.ChatCommands.Parsers.OptionalDouble("size", DefaultPassingSize),
                    sapi.ChatCommands.Parsers.OptionalInt("limit", ForecastLength),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (pos, code, days, size, limit) = (((Vec3d)args[4]).Clone(), TypeCode(args[0]), (double)args[1], (double)args[2], (int)args[3]);
                    return days > 0 ? Later(sea, sapi, args, () => Passing(sea, sapi, pos, code, days, size, limit)) : NoDays;
                })
            .EndSubCommand()
            .BeginSubCommand("stage")
                .WithDescription("Put a storm over your position at a peak wind in m/s, held until a restart and standing still with its sea built: a gale is a broad low, radius in km its e-folding, a hurricane a warm core, radius in km its core's; 'clear' removes the staged ones")
                .RequiresPlayer()
                .WithArgs(sapi.ChatCommands.Parsers.Word("type", ["gale", "hurricane", "clear"]),
                    sapi.ChatCommands.Parsers.OptionalDouble("peak", double.NaN),
                    sapi.ChatCommands.Parsers.OptionalDouble("radius", double.NaN))
                .HandleWith(args => TextCommandResult.Success(Stage(sea, sapi, args.Caller.Pos, (string)args[0], (double)args[1], (double)args[2])))
            .EndSubCommand()
            .BeginSubCommand("rain")
                .WithDescription("The worldgen climate here as the model reads it and as the world gives it, and the share of the time the model rains here over the coming days, from the large weather and from showers and thunderstorms")
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("days", DefaultForecastDays),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (pos, days) = (((Vec3d)args[1]).Clone(), (double)args[0]);
                    var world = sapi.World.BlockAccessor.GetClimateAt(new BlockPos((int)pos.X, sapi.World.SeaLevel + LiftlessBlocks, (int)pos.Z, Dimensions.NormalWorld), EnumGetClimateMode.WorldGenValues);
                    return days > 0 ? Later(sea, sapi, args, () => Rain(sea, pos, days * sapi.World.Calendar.HoursPerDay, world)) : NoDays;
                })
            .EndSubCommand()
            .BeginSubCommand("sky")
                .WithDescription("The cloud over a place, height by height: the air's temperature, its water over saturation, the share of it in cloud and its optical depth")
                .WithArgs(sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var pos = ((Vec3d)args[0]).Clone();
                    return Later(sea, sapi, args, () => Sky(sea, pos, sea.Clock.Hours));
                })
            .EndSubCommand()
            .BeginSubCommand("fog")
                .WithDescription("The nearest open sea in fog now within a range of you, where the air cools to the water below its dew point")
                .RequiresPlayer()
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("range", DefaultStormRange))
                .HandleWith(args =>
                {
                    var (pos, range) = (args.Caller.Pos.Clone(), (double)args[0]);
                    return Later(sea, sapi, args, () => Fog(sea, sapi, pos, range));
                })
            .EndSubCommand()
            .BeginSubCommand("cloudiness")
                .WithDescription("How cloudy a place is over the coming days: the mean cover, and the share of hours clear, broken and overcast, of each part of the cloud")
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("days", DefaultSeriesDays),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (days, pos) = ((double)args[0], ((Vec3d)args[1]).Clone());
                    return days > 0 ? Later(sea, sapi, args, () => Cloudiness(sea, pos, sea.Clock.Hours, days * sapi.World.Calendar.HoursPerDay)) : NoDays;
                })
            .EndSubCommand()
            .BeginSubCommand("series")
                .WithDescription("The weather at a place every few hours over the coming days: pressure, wind, rain, the air's warmth and the storm over it")
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("days", DefaultSeriesDays),
                    sapi.ChatCommands.Parsers.OptionalDouble("step", DefaultSeriesStepHours),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (days, step, pos) = ((double)args[0], (double)args[1], ((Vec3d)args[2]).Clone());
                    return days > 0 && step > 0 ? Later(sea, sapi, args, () => Series(sea, pos, sea.Clock.Hours, days * sapi.World.Calendar.HoursPerDay, step)) : NoDays;
                })
            .EndSubCommand()
            .BeginSubCommand("draw")
                .WithDescription("Draws the weather round a place as a picture, a pixel square for each climate cell, or finer for the showers and lightning, some hours from now; radius 0 is the layer's own: " + LayerCodes)
                .WithArgs(sapi.ChatCommands.Parsers.Word("layer", LayerNames),
                    sapi.ChatCommands.Parsers.OptionalDouble("hours", 0),
                    sapi.ChatCommands.Parsers.OptionalInt("radius", 0),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (layer, hours, radius, pos) = (Layer(args[0]), sea.Clock.Hours + (double)args[1], (int)args[2], ((Vec3d)args[3]).Clone());
                    return Later(sea, sapi, args, () => Draw(sea, layer, pos, radius, hours));
                })
            .EndSubCommand()
            .BeginSubCommand("film")
                .WithDescription("Draws the weather round a place as a picture every few hours over the coming days, a frame a picture in one folder; radius 0 is the layer's own: " + LayerCodes)
                .WithArgs(sapi.ChatCommands.Parsers.Word("layer", LayerNames),
                    sapi.ChatCommands.Parsers.OptionalDouble("days", DefaultFilmDays),
                    sapi.ChatCommands.Parsers.OptionalDouble("step", DefaultFilmStepHours),
                    sapi.ChatCommands.Parsers.OptionalInt("radius", 0),
                    sapi.ChatCommands.Parsers.OptionalWorldPosition("position"))
                .HandleWith(args =>
                {
                    var (layer, days, step, radius, pos) = (Layer(args[0]), (double)args[1], (double)args[2], (int)args[3], ((Vec3d)args[4]).Clone());
                    if (days <= 0 || step <= 0) return NoDays;
                    return Later(sea, sapi, args, () => Film(sea, layer, pos, radius, sea.Clock.Hours, days * sapi.World.Calendar.HoursPerDay, step, sapi.World.Calendar.HoursPerDay));
                })
            .EndSubCommand()
            .BeginSubCommand("currents")
                .WithDescription("The warmest, the coldest and the fastest current within a range of you, up to 8000 blocks")
                .RequiresPlayer()
                .WithArgs(sapi.ChatCommands.Parsers.OptionalDouble("range", DefaultCurrentRange))
                .HandleWith(args => TextCommandResult.Success(Currents(sea, sapi, args.Caller.Pos, (double)args[0])))
            .EndSubCommand()
            .BeginSubCommand("budget")
                .WithDescription("Server time spent in sea and weather since the last call")
                .HandleWith(_ => TextCommandResult.Success(sea.Budget.Report()))
            .EndSubCommand();
    }

    public static void Register(SeaWeatherSystem sea, ICoreClientAPI capi)
    {
        capi.ChatCommands.Create("seas")
            .WithDescription("Rough Seas: the sea and weather state as this client reads it from the server's map")
            .HandleWith(_ => TextCommandResult.Success(Here(sea, capi, capi.World.Player.Entity.Pos.XYZ)));
        capi.ChatCommands.Create("sky")
            .WithDescription("Rough Seas: the sky over you as this client draws it: the cloud on the map, the tile overhead, the light through it and the fog")
            .HandleWith(_ => TextCommandResult.Success(VanillaSky.Describe()));
    }

    private static string Here(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos)
    {
        var state = sea.At(pos.X, pos.Z);
        var force = sea.Config.Beaufort.First(row => row.Force == state.Beaufort);
        var vanilla = api.World.BlockAccessor.GetWindSpeedAt(pos);
        var storm = state.StormPresence <= 0 ? "no storm" : $"{state.StormCode ?? "storm"} at {state.StormPresence:P0}";
        var current = sea.CurrentAt(pos.X, pos.Z);
        return $"{api.Side} at {Coordinates(api, pos.X, pos.Z)}, latitude {Latitude(api, pos.Z):0.0}°, hour {sea.Clock.Hours:0.00}: "
            + $"wind from {state.WindFromDegrees:0}° at {state.WindSpeed:0.0} m/s, Beaufort {state.Beaufort} ({force.Name}); "
            + $"waves {state.WaveHeight:0.0} m every {state.WavePeriod:0.0} s; {storm}, rain {Rainfall(api, pos):P0} ({sea.Source.Sample(pos.X, pos.Z).RainMmPerHour:0.0} mm/h on the map); "
            + $"current toward {current.TowardDegrees:0}° at {current.Speed:0.00} m/s, water {current.WaterCelsius:0.0} °C{FromCurrent(current)}; "
            + $"vanilla wind ({vanilla.X:0.00}, {vanilla.Z:0.00})";
    }

    private static string Rain(SeaWeatherSystem sea, Vec3d pos, double span, ClimateCondition? world)
    {
        const double stepHours = 0.1;
        var weather = sea.Model.Weather;
        var (celsius, rainfall) = weather.Climate.At(pos.X, pos.Z);
        var now = sea.Clock.Hours;
        var hours = Enumerable.Range(0, (int)Math.Ceiling(span / stepHours)).Select(step => now + step * stepHours).ToArray();
        bool[] Raining(System.Func<double, double> rain) => hours.Select(hour => SeaWeatherModel.Rains(sea.Config.Air.Cloudness(rain(hour)))).ToArray();
        double Share(bool[] raining) => (double)raining.Count(wet => wet) / raining.Length;
        string Spells(bool[] raining)
        {
            var spells = new List<double>();
            var run = 0;
            foreach (var wet in raining.Append(false))
            {
                if (wet) run++;
                else if (run > 0) (spells, run) = (spells.Append(run * stepHours).ToList(), 0);
            }
            return spells.Count == 0 ? "no spells" : $"{spells.Count} spells, the longest {spells.Max():0.0} h, {spells.Count(hoursLong => hoursLong >= 12)} of 12 h or more";
        }
        var all = Raining(hour => weather.RainMmPerHour(pos.X, pos.Z, hour));
        var large = Raining(hour => weather.LargeRainMmPerHour(pos.X, pos.Z, hour));
        var cells = Raining(hour => weather.SmallStorms.At(pos.X, pos.Z, hour).RainMmPerHour);
        var worldClimate = world == null ? "not built here" : $"{world.WorldGenTemperature:0.0} °C, rainfall {world.WorldgenRainfall:0.00} eight blocks above the sea";
        return $"Worldgen climate here: the model reads {celsius:0.0} °C, rainfall {rainfall:0.00}; the world gives {worldClimate}. "
            + $"Over the next {span:0} hours it rains {Share(all):P1} of the time ({Spells(all)}): the large weather {Share(large):P1} ({Spells(large)}), "
            + $"showers and thunderstorms {Share(cells):P1} ({Spells(cells)})";
    }

    private static string Storms(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, double range)
    {
        var now = sea.Clock.Hours;
        var lows = sea.Model.Weather.Lows;
        var found = lows.Alive(pos.X, pos.Z, now, range)
            .Select(low => (low, state: low.StateAt(now)))
            .OrderBy(entry => Distance((entry.state.X, entry.state.Z), pos))
            .Select(entry => Describe(sea, api, entry.low, pos, now))
            .ToArray();
        return found.Length == 0 ? $"No lows or highs within {range:0} blocks" : string.Join("\n", found);
    }

    private static string Describe(SeaWeatherSystem sea, ICoreAPI api, PressureSystem low, Vec3d pos, double now)
    {
        var weather = sea.Model.Weather;
        var state = low.StateAt(now);
        var later = low.StateAt(Math.Min(low.DiesHours, now + 1));
        var name = low is Low storm ? weather.Lows.Name(storm, state)?.Code : null;
        var peak = state.PeakMps;
        var depth = (state.BroadPascals + low.TightPascals(state.TightMps, sea.Config.Air.AirDensity)) / 100;
        var heading = Compass.TowardDegrees(later.X - state.X, later.Z - state.Z);
        var speed = Math.Sqrt((later.X - state.X) * (later.X - state.X) + (later.Z - state.Z) * (later.Z - state.Z));
        var kind = name ?? low.Kind;
        return $"{kind}: {Distance((state.X, state.Z), pos):0} blocks away bearing {Compass.FromDegrees(pos.X - state.X, pos.Z - state.Z):0}°, centre {Coordinates(api, state.X, state.Z)}, "
            + $"{depth:0.0} hPa {(low is Low ? "deep" : "high")}, winds to {peak:0} m/s, warm core {state.TightMps:0} m/s, "
            + $"heading {heading:0}° at {speed:0} blocks/h, born {now - low.BornHours:0} h ago, {low.DiesHours - now:0} h left";
    }

    private static string Cells(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, double range)
    {
        var now = sea.Clock.Hours;
        var found = sea.Model.Weather.SmallStorms.Alive(pos.X, pos.Z, now, range).Select(storm =>
        {
            var falling = storm.Downpours.Where(cell => cell.IsAlive(now)).ToArray();
            var light = storm.Light is { } rain && rain.Falls(now) ? rain : null;
            var (x, z) = light?.At(now) ?? falling[0].At(now);
            var downpours = falling.Length == 0 ? "no downpours left" : $"{falling.Length} downpours of {falling.Min(cell => cell.PeakMmPerHour):0} to {falling.Max(cell => cell.PeakMmPerHour):0} mm/h, "
                + $"{falling.Min(cell => 2 * cell.RadiusMetres) / 1000:0.0} to {falling.Max(cell => 2 * cell.RadiusMetres) / 1000:0.0} km across, tops to {falling.Max(cell => cell.TopMetres) / 1000:0.0} km, "
                + $"gust fronts to {falling.Max(cell => cell.GustFrontMps(now)):0.0} m/s, {falling.Sum(cell => cell.StrikesPerMinute):0.00} strikes a minute";
            var lightly = light == null ? "no light rain round it" : $"light rain of {light.MmPerHour:0.0} mm/h, {2 * light.RadiusMetres(now) / 1000:0} km across";
            return $"{ConvectiveWords.Of(storm.Kind)}: {Distance((x, z), pos):0} blocks away bearing {Compass.FromDegrees(pos.X - x, pos.Z - z):0}°, centre {Coordinates(api, x, z)}, "
                + $"grown of {storm.CellCount} cells; {downpours}; {lightly}; born {now - storm.BornHours:0.0} h ago, {storm.DiesHours - now:0.0} h left";
        }).ToArray();
        return found.Length == 0 ? $"No showers or thunderstorms within {range:0} blocks" : string.Join("\n", found);
    }

    private static string Food(SeaWeatherSystem sea, Vec3d pos)
    {
        var food = sea.Model.Weather.Convection.At(pos.X, pos.Z, sea.Clock.Hours);
        var sounding = food.Sounding;
        return $"Surface air {sounding.ParcelCelsius:0.0} °C with {food.Humidity * 1000:0.0} g/kg under a friction layer of {food.LayerPascals / 100:0} hPa, sea {food.SeaShare:P0}: "
            + $"cloud base {sounding.LclMetres:0} m, free from {sounding.LfcMetres:0} m to {sounding.ElMetres:0} m, CAPE {sounding.Cape:0} J/kg, "
            + $"{sounding.LclExcessKelvin:0.0} K against the column at its base and {food.TriggerKelvin:0.0} K from {food.LiftMps * 100:0.0} cm/s of lift: {(food.Triggered ? "set off" : "held back")}; "
            + $"wet bulb {sounding.WetBulbCelsius:0.0} °C, DCAPE {sounding.Dcape:0} J/kg; {(food.Stirring ? "stirred from below" : "no thermals")}, feeding {food.StormsPerHour:0.00} storms an hour; "
            + $"storms move toward {Compass.TowardDegrees(food.SteerX, food.SteerZ):0}° at {Math.Sqrt(food.SteerX * food.SteerX + food.SteerZ * food.SteerZ):0.0} m/s";
    }

    private static string[] LayerNames => WeatherLayer.All.Select(layer => layer.Code).ToArray();

    private static string LayerCodes => string.Join(", ", LayerNames);

    private static WeatherLayer Layer(object code) => WeatherLayer.All.First(layer => layer.Code == (string)code);

    private static string PictureFolder => Path.Combine(GamePaths.DataPath, "RoughSeas", "weather");

    private static string Series(SeaWeatherSystem sea, Vec3d pos, double fromHours, double hours, double stepHours)
    {
        var weather = sea.Model.Weather;
        var lines = new List<string> { "hour: hPa, wind from° m/s, rain mm/h (rising cm/s: converging, slope, upglide), air's warmth °C, storm; cloud: layer cover τ, cumulus cover τ m" };
        for (var at = fromHours; at <= fromHours + hours; at += stepHours)
        {
            var wind = weather.Wind(pos.X, pos.Z, at);
            lines.Add($"{at - fromHours,5:0}: {weather.Pascals(pos.X, pos.Z, at) / 100,6:0.0}, {Compass.FromDegrees(wind.X, wind.Z),3:0}° {wind.Speed,4:0.0}, "
                + $"{weather.RainMmPerHour(pos.X, pos.Z, at),4:0.0} ({weather.Rising.Converging(pos.X, pos.Z, at) * 100,5:0.0} {weather.Rising.Lifted(pos.X, pos.Z, at) * 100,5:0.0} "
                + $"{weather.Upglide.MetresPerSecond(pos.X, pos.Z, at) * 100,5:0.0}), {weather.AirWarmth(pos.X, pos.Z, at),5:0.0}, {wind.StormCode ?? "-"}; "
                + Cloud(weather.CloudsAt(pos.X, pos.Z, at)));
        }
        return string.Join("\n", lines);
    }

    private static string Sky(SeaWeatherSystem sea, Vec3d pos, double hours)
    {
        var weather = sea.Model.Weather;
        var air = weather.Air.At(pos.X, pos.Z, hours);
        var lines = new List<string>
        {
            $"lower air {air.WarmCelsius:0.0} °C, {air.Humidity * 1000:0.00} g/kg, up to its cloud base at {air.Upper(weather.AirLevels).FootMetres:0} m, {air.SurfacePascals / 100:0} hPa at the ground",
            "cloud: layer cover τ, cumulus cover τ m: " + Cloud(weather.CloudsAt(pos.X, pos.Z, hours)),
            "m: °C, of saturation, in cloud, τ"
        };
        lines.AddRange(weather.Clouds.Levels(air).Where(level => !level.Low || level.Metres % 500 < 100)
            .Select(level => $"{level.Metres,6:0}{(level.Low ? "*" : " ")}: {level.Celsius,6:0.0}, {level.Saturation,5:0.00}, {level.Share,4:0.00}, {level.OpticalDepth,6:0.00}"));
        return string.Join("\n", lines);
    }

    private static string Fog(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, double range)
    {
        const int stepBlocks = 256;
        const double foggy = 0.5;
        var weather = sea.Model.Weather;
        var hours = sea.Clock.Hours;
        var steps = (int)(range / stepBlocks);
        var found = Enumerable.Range(-steps, 2 * steps + 1)
            .SelectMany(i => Enumerable.Range(-steps, 2 * steps + 1).Select(j => (X: pos.X + i * stepBlocks, Z: pos.Z + j * stepBlocks)))
            .Where(at => sea.Model.IsSea(at.X, at.Z))
            .OrderBy(at => (at.X - pos.X) * (at.X - pos.X) + (at.Z - pos.Z) * (at.Z - pos.Z))
            .Select(at => (at.X, at.Z, Water: weather.Current(at.X, at.Z, hours).WaterCelsius, Air: weather.Air.At(at.X, at.Z, hours)))
            .Select(at => (at.X, at.Z, at.Water, at.Air, Fog: Clouds.Condenses(sea.Config.Sky, at.Air.Humidity + at.Air.Fog, at.Water, sea.Config.Air.SurfacePascals, liquid: true)))
            .FirstOrDefault(at => at.Fog.Share > foggy);
        return found.Air.Humidity == 0 ? $"No open sea in fog within {range:0} blocks"
            : $"fog at {Coordinates(api, found.X, found.Z)}: air {found.Air.WarmCelsius:0.0} °C at {found.Air.Humidity * 1000:0.00} g/kg over water at {found.Water:0.0} °C, {found.Fog.Share:P0} of it in fog";
    }

    private static string Cloudiness(SeaWeatherSystem sea, Vec3d pos, double fromHours, double hours)
    {
        const double clear = 0.1, overcast = 0.9, stepHours = 3;
        var weather = sea.Model.Weather;
        var all = Enumerable.Range(0, (int)(hours / stepHours)).Select(i => weather.CloudsAt(pos.X, pos.Z, fromHours + i * stepHours)).ToArray();
        string Shares(System.Func<CloudCover, double> of) =>
            $"mean {all.Average(of):0.00}, clear {all.Count(c => of(c) < clear) / (double)all.Length:P0}, broken {all.Count(c => of(c) is >= clear and <= overcast) / (double)all.Length:P0}, overcast {all.Count(c => of(c) > overcast) / (double)all.Length:P0}";
        var optics = sea.Config.Sky.Optics;
        return $"{all.Length} samples every {stepHours} h\nall: {Shares(c => c.Cover)}\nlayer: {Shares(c => c.LayerCover)}, in-cloud τ median {Median(all.Where(c => c.LayerCover > clear).Select(c => c.LayerOpticalDepth)):0.0}\n"
            + $"cumulus: {Shares(c => c.CumulusCover)}\nlight through: mean {all.Average(c => c.Transmits(optics)):0.00}";
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
    }

    private static string Cloud(CloudCover clouds) =>
        $"{clouds.LayerCover,4:0.00} {clouds.LayerOpticalDepth,5:0.0}, {clouds.CumulusCover,4:0.00} {clouds.CumulusOpticalDepth,5:0.0} {clouds.CumulusMetres,4:0}";

    private static string Draw(SeaWeatherSystem sea, WeatherLayer layer, Vec3d pos, int radius, double hours)
    {
        var picture = new WeatherPicture(sea.Model.Weather, sea.Climate.Map.Static);
        radius = radius > 0 ? radius : layer.RadiusBlocks;
        return picture.Draw(layer, pos.X, pos.Z, radius, hours, $"hour {hours:0}", Path.Combine(PictureFolder, $"{layer.Code}-{hours:0}-{(int)pos.X}-{(int)pos.Z}.png"));
    }

    private static string Film(SeaWeatherSystem sea, WeatherLayer layer, Vec3d pos, int radius, double fromHours, double hours, double stepHours, double hoursPerDay)
    {
        var picture = new WeatherPicture(sea.Model.Weather, sea.Climate.Map.Static);
        radius = radius > 0 ? radius : layer.RadiusBlocks;
        var folder = Path.Combine(PictureFolder, $"film-{layer.Code}-{fromHours:0}-{(int)pos.X}-{(int)pos.Z}");
        var started = DateTime.UtcNow;
        var frames = (int)Math.Floor(hours / stepHours) + 1;
        for (var frame = 0; frame < frames; frame++)
        {
            var at = fromHours + frame * stepHours;
            var day = at / hoursPerDay;
            var clock = TimeSpan.FromHours((day - Math.Floor(day)) * 24);
            picture.Draw(layer, pos.X, pos.Z, radius, at, $"day {Math.Floor(day):0} {clock:hh\\:mm}, month {sea.Model.Weather.YearRel(at) * 12 + 1:0.0}", WeatherPicture.Frame(folder, layer, frame));
            if (frame % 20 == 0) sea.Log("film {0}: frame {1} of {2}, {3:0} s", layer.Code, frame + 1, frames, (DateTime.UtcNow - started).TotalSeconds);
        }
        return $"{frames} frames in {folder}";
    }

    private static TextCommandResult Later(SeaWeatherSystem sea, ICoreServerAPI sapi, TextCommandCallingArgs args, Func<string> answer)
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
            sea.Logs().Error(error);
            Reply($"Failed: {error.InnerException?.Message}", EnumChatType.CommandError);
        }, "roughseas-seas-command"));
        return TextCommandResult.Deferred;
    }

    private static string? TypeCode(object type) => (string)type == AnyType ? null : (string)type;

    private static IEnumerable<T> Limited<T>(IEnumerable<T> entries, int limit) => limit > 0 ? entries.Take(limit) : entries;

    private static double LeastMps(SeaWeatherSystem sea, string? code) =>
        code == null ? sea.Config.Lows.Names[0].MinMps : sea.Config.Lows.Names.First(name => name.Code == code).MinMps;

    private static (LowState State, double Hours, double Mps) Peak(Low low) =>
        low.Track.Select((state, step) => (state, hours: low.BornHours + step * low.StepHours, mps: state.PeakMps)).MaxBy(entry => entry.mps);

    private static string Forecast(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, string? code, double days, double range, int limit)
    {
        var now = sea.Clock.Hours;
        var least = LeastMps(sea, code);
        var storms = sea.Model.Weather.Lows.Born(pos.X, pos.Z, now, now + days * api.World.Calendar.HoursPerDay, range)
            .OfType<Low>()
            .Select(low => (low, peak: Peak(low)))
            .Where(entry => entry.peak.Mps >= least && (code == null || sea.Config.Lows.NameOf(entry.peak.Mps)?.Code == code))
            .OrderByDescending(entry => entry.peak.Mps);
        var lines = Limited(storms, limit)
            .Select(entry =>
            {
                var (low, peak) = entry;
                var name = sea.Config.Lows.NameOf(peak.Mps)!.Code;
                var under = Roughest(sea.Model, low, peak.Hours) is var (x, z, state)
                    ? $"its roughest open sea Beaufort {state.Beaufort}, waves {state.WaveHeight:0.0} m, at {Coordinates(api, x, z)}"
                    : "no open sea under it";
                return $"{name} of {peak.Mps:0} m/s, warm core {peak.State.TightMps:0} m/s: peaks in {peak.Hours - now:0} h (born in {low.BornHours - now:0} h, lives {low.DiesHours - low.BornHours:0} h) "
                    + $"at {Coordinates(api, peak.State.X, peak.State.Z)}, {Distance((peak.State.X, peak.State.Z), pos):0} blocks away; {under}, water {sea.Model.CurrentAt(peak.State.X, peak.State.Z).WaterCelsius:0} °C";
            })
            .ToArray();
        return lines.Length == 0 ? $"No {code ?? "storm"} is born within {range:0} blocks in the next {days:0} days" : string.Join("\n", lines);
    }

    private static string Passing(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, string? code, double days, double size, int limit)
    {
        var now = sea.Clock.Hours;
        var hoursPerDay = api.World.Calendar.HoursPerDay;
        var names = sea.Config.Lows.Names.Where(name => code == null || name.Code == code).Select(name => name.Code).ToHashSet();
        var half = size / 2;
        (double X, double Z)[] corners = [(0, 0), (-half, -half), (half, -half), (-half, half), (half, half)];
        var weather = sea.Model.Weather;
        var survey = new StormSurvey(StormSurvey.Over(now, now + days * hoursPerDay, PassStepHours, hours => corners
            .Select(corner => weather.StormsAt(pos.X + corner.X, pos.Z + corner.Z, hours))
            .Where(storms => storms.StormCode != null && names.Contains(storms.StormCode))
            .DefaultIfEmpty()
            .MaxBy(storms => storms.Presence), stormCode => LeastMps(sea, stormCode)), now, now + days * hoursPerDay);
        var types = string.Join(", ", survey.ByType.Select(type => $"{type.Count} {type.Code}"));
        var summary = $"{survey.Passes.Count} {code ?? "storm"}s over the {size:0}-block square at {Coordinates(api, pos.X, pos.Z)}, latitude {Latitude(api, pos.Z):0.0}°, in {days:0} days"
            + (survey.Passes.Count == 0 ? ", " : $" ({types}): one every {days / survey.Passes.Count:0.0} days, ")
            + $"a storm over it {survey.CoveredHours / survey.Hours:P0} of the time, the longest calm {survey.LongestCalmHours / hoursPerDay:0.0} days";
        var passes = Limited(survey.Passes, limit).Select(pass =>
            $"{pass.Code}: over it in {(pass.FromHours - now) / hoursPerDay:0.0} days for {pass.Hours:0.0} h, at most {pass.Presence:P0} of a gale's wind there");
        return string.Join("\n", passes.Prepend(summary));
    }

    private static string Stage(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, string code, double peak, double radiusKm)
    {
        var lows = sea.Model.Weather.Lows;
        if (code == "clear")
        {
            lows.Unstage();
            sea.ForgetWeather();
            return "Staged storms removed";
        }

        var config = sea.Config.Lows;
        var wanted = double.IsNaN(peak) ? config.Names.First(name => name.Code == code).MinMps + 5 : peak;
        var now = sea.Clock.Hours;
        var hurricane = code == config.Names[^1].Code;
        var radius = !double.IsNaN(radiusKm) ? radiusKm
            : hurricane ? (config.TightRadiusKm.Min + config.TightRadiusKm.Max) / 2 : LowLife.BroadMetres((config.WavelengthKm.Min + config.WavelengthKm.Max) / 2 * 1000) / 1000;
        var staged = lows.Stage(pos.X, pos.Z, now, wanted, radius, hurricane);
        sea.ForgetWeather();
        return $"Staged {Describe(sea, api, staged, pos, now)}";
    }

    private static (double X, double Z, SeaState State)? Roughest(ISeaModel model, Low low, double hours)
    {
        var state = low.StateAt(hours);
        var reach = low.GaleReachMetres / BlockMetresOf(model);
        return ForecastReaches
            .SelectMany(share => Enumerable.Range(0, ForecastBearings).Select(i => (share, angle: i * 2 * Math.PI / ForecastBearings)))
            .Select(probe => (X: state.X + Math.Sin(probe.angle) * probe.share * 3 * reach, Z: state.Z + Math.Cos(probe.angle) * probe.share * 3 * reach))
            .Where(point => model.IsSea(point.X, point.Z))
            .Select(point => ((double X, double Z, SeaState State)?)(point.X, point.Z, model.At(point.X, point.Z, hours)))
            .MaxBy(probe => probe!.Value.State.WaveHeight);
    }

    private static double BlockMetresOf(ISeaModel model) => model is SeaModel sea ? sea.Weather.Globe.BlockMetres : 200;

    private static string Currents(SeaWeatherSystem sea, ICoreAPI api, Vec3d pos, double range)
    {
        range = Math.Clamp(range, 0, MaxCurrentRange);
        var reach = (int)(range / CurrentScanStep);
        var offsets = Enumerable.Range(-reach, 2 * reach + 1).Select(i => i * CurrentScanStep).ToArray();
        var samples = offsets
            .SelectMany(dx => offsets.Select(dz => (X: pos.X + dx, Z: pos.Z + dz)))
            .Where(at => Distance(at, pos) <= range)
            .Select(at => (at.X, at.Z, Current: sea.Model.CurrentAt(at.X, at.Z)))
            .ToArray();
        var warm = samples.MaxBy(sample => sample.Current.WarmthCelsius);
        var cold = samples.MinBy(sample => sample.Current.WarmthCelsius);
        var fast = samples.MaxBy(sample => sample.Current.Speed);
        return $"Warmest: {Describe(api, warm.Current, warm.X, warm.Z, pos)}\n"
            + $"Coldest: {Describe(api, cold.Current, cold.X, cold.Z, pos)}\n"
            + $"Fastest: {Describe(api, fast.Current, fast.X, fast.Z, pos)}";
    }

    private static string Describe(ICoreAPI api, SeaCurrent current, double x, double z, Vec3d pos) =>
        $"toward {current.TowardDegrees:0}° at {current.Speed:0.00} m/s, water {current.WaterCelsius:0.0} °C{FromCurrent(current)}, "
        + $"at {Coordinates(api, x, z)}, {Distance((x, z), pos):0} blocks away bearing {Compass.FromDegrees(pos.X - x, pos.Z - z):0}°";

    private static double Latitude(ICoreAPI api, double z) => (api.World.Calendar.OnGetLatitude?.Invoke(z) ?? 0.5) * 90;

    private static float Rainfall(ICoreAPI api, Vec3d pos) =>
        api.World.BlockAccessor.GetClimateAt(pos.AsBlockPos, EnumGetClimateMode.NowValues)?.Rainfall ?? 0;

    private static string FromCurrent(SeaCurrent current) =>
        current.WarmthCelsius is { } warmth ? $" ({Math.Round(warmth, 1) + 0.0:+0.0;-0.0} from the current)" : "";

    private static double Distance((double X, double Z) centre, Vec3d pos) =>
        Math.Sqrt((centre.X - pos.X) * (centre.X - pos.X) + (centre.Z - pos.Z) * (centre.Z - pos.Z));

    private static string Coordinates(ICoreAPI api, double x, double z) =>
        $"{x - api.World.BlockAccessor.MapSizeX / 2:0} {z - api.World.BlockAccessor.MapSizeZ / 2:0}";
}
