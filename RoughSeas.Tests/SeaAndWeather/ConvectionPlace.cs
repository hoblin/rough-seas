using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

/// <summary>A place whose air, ground and wind are the same everywhere, for growing showers and thunderstorms on.</summary>
internal sealed record ConvectionPlace(double ColumnCelsius = 23, double Humidity = 0.014, double SeaShare = 0, double WaterCelsius = 20,
    double LiftMps = 0.01, double SteerX = 8, double SteerZ = 0, double WindX = 4, double WindZ = 0, Func<double, double>? Daytime = null,
    double MoisteningPerBlock = 0, double WarmingPerBlock = 0, double RainingOutMps = 0, double Tropics = 0, double TropicalCelsius = 27)
{
    public const double Sea = 101325;

    public static readonly ConvectionConfig Config = Fixtures.Config().Convection;
    public static readonly Column Overhead = new(Config.Column);
    public static readonly Globe World = new(_ => 45, Fixtures.BlockMetres);

    /// <summary>A summer afternoon over land: the day warms the surface air 5 K over the column, a kelvin more each hour.</summary>
    public static readonly ConvectionPlace MuggyAfternoon = new();

    /// <summary>Dry land near the equator of a vanilla world, as warm as its latitude's sea, with a fifth of the vapour its air could hold.</summary>
    public static readonly ConvectionPlace TropicalDesert = new(ColumnCelsius: 36, TropicalCelsius: 36, Humidity: 0.0076, LiftMps: -0.02, Daytime: hours => 7 + hours, Tropics: 1);

    private Func<double, double> Day => Daytime ?? (hours => 5 + hours);

    public Convection Convection() => new(Config, Fixtures.Config().Air, Overhead, World,
        airAt: (x, _, _) => new AirSample(0, Humidity + MoisteningPerBlock * x),
        usualCelsius: (x, _, _) => ColumnCelsius + WarmingPerBlock * x,
        seaShare: (_, _) => SeaShare,
        waterCelsius: (_, _, _) => WaterCelsius,
        daysHeat: (_, _, hours) => new DaysHeat(Day(hours), 0),
        tropics: (_, _) => Tropics,
        convecting: (_, _) => new SurfaceAir(TropicalCelsius, 0.7 * Moisture.Saturation(TropicalCelsius, Sea)),
        lift: (_, _, _) => LiftMps,
        groundLift: (_, _, _) => LiftMps,
        flow: (_, _, _) => new AirFlow(WindX, WindZ, RainingOutMps),
        steering: (_, _, _) => (SteerX, SteerZ),
        surfaceWind: (_, _, _) => (WindX, WindZ));

    public CellLife Life() => new(Config, Fixtures.Config().Air, World, Convection());

    public CellChain? Chain(double renewal = 0, double kept = 0) => Life().Live((0, 0, 0, 0), 0, 0, 0, 0, renewal, kept).Chain;

    public ConvectiveCell Cell() => Life().Cell(Convection().At(0, 0, 0), 0, 0, 0);

    public ConvectiveCells Cells(long seed = 42) => new(Config, seed, World, Life());
}
