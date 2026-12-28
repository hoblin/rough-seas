using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Linq;
using RoughSeas.Climate;
using RoughSeas.Logging;
using RoughSeas.Water;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;
using Vintagestory.Server;
using Vintagestory.ServerMods;

namespace RoughSeas.SeaAndWeather;

public class SeaWeatherSystem : ModSystem, ISeaWeather
{
    private const double DiurnalMeanHour = 10;
    public const string Channel = "roughseas:seamap";

    private ICoreAPI api = null!;
    private Lazy<SeaWeatherConfig> config = null!;
    private Lazy<SeaModel>? model;
    private SeaMapClient? map;
    private SeaMapServer? server;
    private ClimateModSystem climate = null!;

    public TickBudget Budget { get; } = new("sea and weather");

    /// <summary>After vanilla's weather systems (0.1), before the Devastation's effects (2).</summary>
    public override double ExecuteOrder() => 1;

    public override void Start(ICoreAPI api)
    {
        this.api = api;
        Clock = new SeaClock(() => api.World?.Calendar);
        config = new Lazy<SeaWeatherConfig>(() => api.Assets.Get<SeaWeatherConfig>(new AssetLocation("roughseas", "config/seaweather.json")));
        api.Network.RegisterChannel(Channel).RegisterMessageType<SeaMapSnapshot>();
        new VanillaWind(this, api).Follow();
        VanillaWeatherPatches.Attach(this, api.Side);
        VanillaAirTemperature.Attach(this, api.Side);
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
        climate = sapi.ModLoader.GetModSystem<ClimateModSystem>();
        model = new Lazy<SeaModel>(() => CreateModel(sapi));
        climate.Calibrated += () =>
        {
            if (model is { IsValueCreated: true }) ForgetWeather();
        };
        sapi.Event.SaveGameLoaded += () => MigrateSettings(sapi);
        new VanillaRain(this, sapi).Follow();
        new VanillaRegions(this, sapi).Drive();
        server = new SeaMapServer(this, sapi);
        server.Start();
        Budget.CountTicks(sapi);
        SeaWeatherCommands.Register(this, sapi);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        map = new SeaMapClient(this, capi);
        map.Start();
        new VanillaRain(this, capi).Follow();
        WindOnCoordinates.Attach(this, capi);
        SeaWeatherCommands.Register(this, capi);
    }

    public override void Dispose()
    {
        VanillaWeatherPatches.Detach(api.Side);
        VanillaAirTemperature.Detach(api.Side);
        if (api.Side == EnumAppSide.Client) WindOnCoordinates.Detach();
    }

    public SeaWeatherConfig Config => config.Value;

    public ClimateModSystem Climate => climate;

    public SeaClock Clock { get; private set; } = null!;
    /// <summary>Clears what the server's model worked out, once no snapshot is being built from it.</summary>
    public void ForgetWeather() => server?.Forget();

    /// <summary>The model, on the server; a client reads the map the server sends instead.</summary>
    public SeaModel Model => model?.Value ?? throw new InvalidOperationException("The sea model runs on the server alone");

    public ISeaSource Source => Map;

    /// <summary>The sea map as clients hold it, which they draw the sea from: on a client the one it reads, on the server the one it sends.</summary>
    public SeaMap Map => (SeaMap?)map ?? server?.Sent ?? throw new InvalidOperationException("The sea map exists once a side has started");

    public string OceanReport(ICoreServerAPI sapi, double x, double z)
    {
        var calibration = climate.Calibration;
        var (water, land) = calibration.Seen;
        var value = climate.Ocean.At((int)Math.Floor(x / WorldOceanMap.PixelSize), (int)Math.Floor(z / WorldOceanMap.PixelSize));
        var wind = Model.Wind(x, z);
        var reach = Model.Upwind(x, z, Compass.Radians(wind.X, wind.Z));
        var reading = calibration.Settled ? "calibrated against the built world" : "the default until the built world shows enough of both";
        return $"ocean map {value} of 255 here, {(Model.IsSea(x, z) ? "open sea" : "not open sea")}; open sea from {calibration.SeaFrom} "
            + $"({reading}: {water} sea and {land} land columns seen); {Model.WaterHere(x, z)}; "
            + $"upwind: {reach.FetchMetres / 1000:0.0} km of fetch over {reach.MeanDepthMetres:0} m of water";
    }

    public SeaState At(double x, double z) => Source.At(x, z);

    public double? AirWarmthAt(double x, double z, double totalDays) => Map.AirWarmth(x, z, totalDays);

    public double WindSpeedAt(double x, double z)
    {
        var (windX, windZ) = Source.Wind(x, z);
        return Math.Sqrt(windX * windX + windZ * windZ);
    }

    // not inlined, or a postfix on it (the bench's /bridge current, another mod's) misses a caller once the JIT warms up
    [MethodImpl(MethodImplOptions.NoInlining)]
    public SeaCurrent CurrentAt(double x, double z) => Source.CurrentAt(x, z);

    public void Log(string format, params object[] args) => this.Logs().Decision("seas", format, args);

    private void MigrateSettings(ICoreServerAPI sapi)
    {
        var config = sapi.WorldManager.SaveGame.WorldConfiguration;
        if (Mechanic.Migrate(config) is { } dangerous)
        {
            Log("world settings: dangerous oceans {0} carried into every mechanic's own setting", dangerous ? "on" : "off");
        }
        Log("world settings: {0}", string.Join(", ", Mechanic.All.Select(mechanic => $"{mechanic} {(mechanic.On(config) ? "on" : "off")}")));
    }

    private int PolarEquatorBlocks => api.World.Config.GetString("polarEquatorDistance", "50000").ToInt(50000);

    /// <summary>The real distance a block across the world stands for: the real pole-to-equator distance over the world's.</summary>
    public double BlockMetres => Config.Waves.RealPolarEquatorMetres / PolarEquatorBlocks;

    private SeaModel CreateModel(ICoreServerAPI sapi)
    {
        var world = sapi.World;
        var calendar = world.Calendar;
        var basins = new OceanBasins(climate.Ocean, climate.Calibration, Config.Currents);
        var polarEquator = PolarEquatorBlocks;
        var blockMetres = BlockMetres;
        var worldClimate = climate.WorldClimate;
        var weather = new SeaWeatherModel(
            world.Seed,
            Config,
            worldClimate,
            climate.Map,
            basins,
            z => calendar.OnGetLatitude?.Invoke(z) ?? 0.5,
            calendar.HoursPerDay,
            calendar.DaysPerYear * calendar.HoursPerDay,
            blockMetres,
            (x, z, hours) => climate.Map.SeaSurfaceCelsius(x, z, hours / calendar.HoursPerDay),
            climate.SeawaterFreezingCelsius,
            (x, z, hours) => SeasonalCelsius(sapi, worldClimate, x, z, hours),
            sapi.WorldManager.MapSizeX,
            sapi.WorldManager.MapSizeZ / 2.0,
            polarEquator,
            (x, z, hours) => TodaysHeat(sapi, worldClimate, x, z, hours));
        return new SeaModel(this, sapi, weather, new WaterBody(sapi, basins, Config.Waves, blockMetres, () => Clock.Hours));
    }

    /// <summary>The game's temperature of a day without the swing of the day: at the hour vanilla's daily swing passes nought.</summary>
    private static double SeasonalCelsius(ICoreServerAPI sapi, WorldClimate climate, double x, double z, double hours) =>
        ClimateCelsius(sapi, climate.At(x, z), x, z, Math.Floor(hours / sapi.World.Calendar.HoursPerDay) + DiurnalMeanHour / 24);

    /// <summary>The game's swing of the day here and over ground without rain, whose days swing the widest.</summary>
    private static DaysHeat TodaysHeat(ICoreServerAPI sapi, WorldClimate climate, double x, double z, double hours)
    {
        var here = climate.At(x, z);
        var days = hours / sapi.World.Calendar.HoursPerDay;
        var mean = Math.Floor(days) + DiurnalMeanHour / 24;
        double Since((double Celsius, double Rainfall) ground) => ClimateCelsius(sapi, ground, x, z, days) - ClimateCelsius(sapi, ground, x, z, mean);
        return new DaysHeat(Since(here), Since((here.Celsius, 0)));
    }

    /// <summary>The game's own temperature at a place and moment, through its climate chain, without the wind's part.</summary>
    private static double ClimateCelsius(ICoreServerAPI sapi, (double Celsius, double Rainfall) ground, double x, double z, double days)
    {
        var (celsius, rainfall) = ground;
        var condition = new ClimateCondition { WorldGenTemperature = (float)celsius, Temperature = (float)celsius, Rainfall = (float)rainfall, WorldgenRainfall = (float)rainfall };
        return VanillaAirTemperature.ClimateAlone(() =>
        {
            ((ServerMain)sapi.World).EventManager.TriggerOnGetClimate(ref condition, new BlockPos((int)x, sapi.World.SeaLevel, (int)z, Dimensions.NormalWorld),
                EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, days);
            return condition.Temperature;
        });
    }

}
