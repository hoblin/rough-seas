using System;
using System.Collections.Generic;
using RoughSeas.Logging;
using RoughSeas.Water;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.ServerMods;
using Vintagestory.ServerMods.NoObf;

namespace RoughSeas.Climate;

public class ClimateModSystem : ModSystem
{
    public const string ChannelName = "roughseas:climate";
    private const string CalibrationKey = "roughseas:oceancalibration";
    private static readonly AssetLocation ConfigAsset = new("roughseas:config/climate.json");

    private ICoreAPI api = null!;
    private Lazy<ClimateConfig> config = null!;
    private Lazy<ClimateMap>? map;
    private WorldClimate? worldClimate;
    private WorldOceanMap? ocean;
    private MaritimeServer? server;
    private MaritimeClient? client;
    private Seasons? seasons;
    private readonly HashSet<(int X, int Z)> calibrated = [];

    public override double ExecuteOrder() => 0.5;

    public ClimateConfig Config => config.Value;

    public Seasons Seasons => seasons ??= new Seasons(Config.Seasons);

    public OceanCalibration Calibration { get; private set; } = null!;

    public event Action? Calibrated;

    public ClimateMap Map => map?.Value ?? throw new InvalidOperationException("The climate's map is worked out on the server alone");

    public WorldClimate WorldClimate => worldClimate ?? throw new InvalidOperationException("The world's climate is read on the server alone");

    public WorldOceanMap Ocean => ocean ?? throw new InvalidOperationException("The world's ocean map is read on the server alone");

    public override void Start(ICoreAPI api)
    {
        this.api = api;
        config = new Lazy<ClimateConfig>(() => api.Assets.Get<ClimateConfig>(ConfigAsset));
        api.Network.RegisterChannel(ChannelName).RegisterMessageType<MaritimePacket>();
        VanillaTemperature.Attach(this, api.Side);
    }

    public override void StartServerSide(ICoreServerAPI sapi)
    {
        Calibration = new OceanCalibration(Config.Ocean);
        var regionSize = sapi.WorldManager.RegionSize;
        worldClimate = new WorldClimate(new RegionMaps((x, z) => sapi.WorldManager.GetMapRegion(x, z)?.ClimateMap, () => ClimateLayer(sapi),
            regionSize / TerraGenConfig.climateMapScale, WorldClimate.Padding), regionSize);
        ocean = new WorldOceanMap(new RegionMaps((x, z) => sapi.WorldManager.GetMapRegion(x, z)?.OceanMap, () => OceanLayer(sapi),
            regionSize / WorldOceanMap.PixelSize, WorldOceanMap.Padding));
        map = new Lazy<ClimateMap>(() => CreateMap(sapi));
        sapi.Event.SaveGameLoaded += () => Calibration.Load(sapi.WorldManager.SaveGame.GetData(CalibrationKey));
        sapi.Event.GameWorldSave += () => sapi.WorldManager.SaveGame.StoreData(CalibrationKey, Calibration.ToBytes());
        server = new MaritimeServer(this, sapi);
        server.Start();
        ClimateCommands.Register(this, sapi);
    }

    public override void StartClientSide(ICoreClientAPI capi)
    {
        client = new MaritimeClient(capi);
        client.Start();
        ClimateCommands.Register(this, capi);
    }

    public override void Dispose()
    {
        VanillaTemperature.Detach(api.Side);
        if (api.Side == EnumAppSide.Server) GenLayerLock.Detach();
    }

    public IClientNetworkChannel Channel(ICoreClientAPI capi) => capi.Network.GetChannel(ChannelName);

    public IServerNetworkChannel Channel(ICoreServerAPI sapi) => sapi.Network.GetChannel(ChannelName);

    public double? MaritimeAt(double x, double z) => map != null ? Map.Static.MaritimeAt(x, z) : client?.At(x, z);

    public static double BlockMetres(ClimateConfig config, IWorldAccessor world) =>
        config.RealPolarEquatorMetres / world.Config.GetString("polarEquatorDistance", "50000").ToInt(50000);

    public void Log(string format, params object[] args) => this.Logs().Decision("climate", format, args);

    public void Calibrate(ICoreServerAPI sapi, int x, int z)
    {
        if (Calibration.Settled) return;
        var surface = new BlockPos(x, sapi.World.SeaLevel - 1, z, Dimensions.NormalWorld);
        if (sapi.World.BlockAccessor.GetChunkAtBlockPos(surface) == null || !calibrated.Add((x, z))) return;
        var water = OpenWater.At(sapi.World.BlockAccessor, surface).LiquidCode == "saltwater";
        if (!Calibration.Add(Ocean.At(x / WorldOceanMap.PixelSize, z / WorldOceanMap.PixelSize), water)) return;
        Log("ocean map calibrated against the built world: open sea from {0} of 255", Calibration.SeaFrom);
        if (map is { IsValueCreated: true }) map.Value.Static.Forget();
        server?.Resend();
        Calibrated?.Invoke();
    }

    private ClimateMap CreateMap(ICoreServerAPI sapi)
    {
        var world = sapi.World;
        var calendar = world.Calendar;
        var regionSize = sapi.WorldManager.RegionSize;
        var landforms = new RegionMaps((x, z) => sapi.WorldManager.GetMapRegion(x, z)?.LandformMap, () => LandformLayer(sapi),
            regionSize / LandformHeights.PixelSize, TerraGenConfig.landformMapPadding);
        var ground = new LandformHeights(landforms, () => NoiseLandforms.landforms?.LandFormsByIndex, Ocean, world.SeaLevel, sapi.WorldManager.MapSizeY);
        var staticMap = new StaticMap(Config.Map, WorldClimate, new SeaShares(Ocean, Calibration), ground, z => calendar.OnGetLatitude?.Invoke(z) ?? 0.5,
            BlockMetres(Config, world), Log);
        Log("static map: cells of {0} blocks, the sea's air reaching {1} km at {2:0} m a block", Config.Map.CellBlocks, Config.Map.MaritimeReachKm, BlockMetres(Config, world));
        return new ClimateMap(staticMap, Seasons, () => calendar.DaysPerYear, () => calendar.SeasonOverride);
    }

    private MapLayerBase? OceanLayer(ICoreServerAPI sapi)
    {
        if (sapi.ModLoader.GetModSystem<GenMaps>()?.oceanGen is not { } layer) return null;
        GenLayerLock.Attach(layer, layer);
        Log("ocean map: built regions' own, and the world's {0} where not built", layer.GetType().Name);
        return layer;
    }

    private MapLayerBase? ClimateLayer(ICoreServerAPI sapi)
    {
        if (sapi.ModLoader.GetModSystem<GenMaps>() is not { climateGen: { } climate } genMaps) return null;
        GenLayerLock.Attach(climate, climate);
        if (genMaps.landformsGen is { } landforms) GenLayerLock.Attach(landforms, climate);
        Log("climate map: built regions' own, and the world's {0} where not built", climate.GetType().Name);
        return climate;
    }

    private MapLayerBase? LandformLayer(ICoreServerAPI sapi)
    {
        if (sapi.ModLoader.GetModSystem<GenMaps>() is not { climateGen: { } climate, landformsGen: { } landforms }) return null;
        GenLayerLock.Attach(climate, climate);
        GenLayerLock.Attach(landforms, climate);
        Log("landform map: built regions' own, and the world's {0} where not built", landforms.GetType().Name);
        return landforms;
    }
}
