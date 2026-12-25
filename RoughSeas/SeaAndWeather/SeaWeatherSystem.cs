using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Linq;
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

    private const string CalibrationKey = "roughseas:oceancalibration";

    private ICoreAPI api = null!;
    private Lazy<SeaWeatherConfig> config = null!;
    private Lazy<SeaModel>? model;
    private SeaMapClient? map;
    private SeaMapServer? server;
    private OceanCalibration? calibration;
    private readonly HashSet<(int X, int Z)> calibrated = [];
    private WorldOceanMap? ocean;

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
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
        calibration = new OceanCalibration(Config.Ocean);
        model = new Lazy<SeaModel>(() => CreateModel(sapi));
        sapi.Event.SaveGameLoaded += () =>
        {
            calibration.Load(sapi.WorldManager.SaveGame.GetData(CalibrationKey));
            MigrateSettings(sapi);
        };
        sapi.Event.GameWorldSave += () => sapi.WorldManager.SaveGame.StoreData(CalibrationKey, calibration.ToBytes());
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
        if (api.Side == EnumAppSide.Client) WindOnCoordinates.Detach();
        if (api.Side == EnumAppSide.Server) GenLayerLock.Detach();
    }

    public SeaWeatherConfig Config => config.Value;

    public SeaClock Clock { get; private set; } = null!;
    /// <summary>The model, on the server; a client reads the map the server sends instead.</summary>
    public SeaModel Model => model?.Value ?? throw new InvalidOperationException("The sea model runs on the server alone");

    public ISeaSource Source => map ?? (ISeaSource)Model;

    /// <summary>The sea map as clients hold it, which they draw the sea from: on a client the one it reads, on the server the one it sends.</summary>
    public SeaMap Map => (SeaMap?)map ?? server?.Sent ?? throw new InvalidOperationException("The sea map exists once a side has started");

    public string OceanReport(ICoreServerAPI sapi, double x, double z)
    {
        var (water, land) = calibration!.Seen;
        var value = Ocean(sapi).At((int)Math.Floor(x / WorldOceanMap.PixelSize), (int)Math.Floor(z / WorldOceanMap.PixelSize));
        var wind = Model.Wind(x, z);
        var reach = Model.Upwind(x, z, Compass.Radians(wind.X, wind.Z));
        var reading = calibration.Settled ? "calibrated against the built world" : "the default until the built world shows enough of both";
        return $"ocean map {value} of 255 here, {(Model.IsSea(x, z) ? "open sea" : "not open sea")}; open sea from {calibration.SeaFrom} "
            + $"({reading}: {water} sea and {land} land columns seen); {Model.WaterHere(x, z)}; "
            + $"upwind: {reach.FetchMetres / 1000:0.0} km of fetch over {reach.MeanDepthMetres:0} m of water";
    }

    public SeaState At(double x, double z) => Source.At(x, z);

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

    private SeaModel CreateModel(ICoreServerAPI sapi)
    {
        var world = sapi.World;
        var calendar = world.Calendar;
        var basins = new OceanBasins(Ocean(sapi), calibration!, Config.Currents);
        var blockMetres = Config.Waves.RealPolarEquatorMetres / world.Config.GetString("polarEquatorDistance", "50000").ToInt(50000);
        var regionSize = sapi.WorldManager.RegionSize;
        var climate = new WorldClimate(new RegionMaps((x, z) => sapi.WorldManager.GetMapRegion(x, z)?.ClimateMap, () => ClimateLayer(sapi),
            regionSize / TerraGenConfig.climateMapScale, WorldClimate.Padding), regionSize);
        var weather = new SeaWeatherModel(
            world.Seed,
            Config,
            climate,
            basins,
            z => calendar.OnGetLatitude?.Invoke(z) ?? 0.5,
            calendar.DaysPerYear * calendar.HoursPerDay,
            blockMetres,
            (x, z, hours) => SeasonalCelsius(sapi, climate, x, z, hours));
        return new SeaModel(this, sapi, weather, new WaterBody(sapi, basins, Config.Waves, blockMetres, () => Clock.Hours));
    }

    private static double SeasonalCelsius(ICoreServerAPI sapi, WorldClimate climate, double x, double z, double hours)
    {
        var (celsius, rainfall) = climate.At(x, z);
        var condition = new ClimateCondition { WorldGenTemperature = (float)celsius, Temperature = (float)celsius, Rainfall = (float)rainfall, WorldgenRainfall = (float)rainfall };
        var days = Math.Floor(hours / sapi.World.Calendar.HoursPerDay) + DiurnalMeanHour / 24;
        ((ServerMain)sapi.World).EventManager.TriggerOnGetClimate(ref condition, new BlockPos((int)x, sapi.World.SeaLevel, (int)z, Dimensions.NormalWorld),
            EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, days);
        return condition.Temperature;
    }

    private WorldOceanMap Ocean(ICoreServerAPI sapi) => ocean ??= new WorldOceanMap(new RegionMaps((x, z) => sapi.WorldManager.GetMapRegion(x, z)?.OceanMap,
        () => OceanLayer(sapi), sapi.WorldManager.RegionSize / WorldOceanMap.PixelSize, WorldOceanMap.Padding));

    private MapLayerBase? OceanLayer(ICoreServerAPI sapi)
    {
        if (sapi.ModLoader.GetModSystem<GenMaps>()?.oceanGen is not { } ocean) return null;
        GenLayerLock.Attach(ocean, ocean);
        Log("ocean map: built regions' own, and the world's {0} where not built", ocean.GetType().Name);
        return ocean;
    }

    private MapLayerBase? ClimateLayer(ICoreServerAPI sapi)
    {
        if (sapi.ModLoader.GetModSystem<GenMaps>() is not { climateGen: { } climate } genMaps) return null;
        GenLayerLock.Attach(climate, climate);
        if (genMaps.landformsGen is { } landforms) GenLayerLock.Attach(landforms, climate);
        Log("climate map: built regions' own, and the world's {0} where not built", climate.GetType().Name);
        return climate;
    }

    public void Calibrate(ICoreServerAPI sapi, int x, int z)
    {
        if (calibration is not { Settled: false }) return;
        var surface = new BlockPos(x, sapi.World.SeaLevel - 1, z, Dimensions.NormalWorld);
        if (sapi.World.BlockAccessor.GetChunkAtBlockPos(surface) == null || !calibrated.Add((x, z))) return;
        var water = OpenWater.At(sapi.World.BlockAccessor, surface).LiquidCode == "saltwater";
        if (!calibration.Add(Ocean(sapi).At(x / WorldOceanMap.PixelSize, z / WorldOceanMap.PixelSize), water)) return;
        Log("ocean map calibrated against the built world: open sea from {0} of 255", calibration.SeaFrom);
        if (model is { IsValueCreated: true }) model.Value.Forget();
    }
}
