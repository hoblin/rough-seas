using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

/// <summary>A place whose air, ground and wind are the same everywhere, for growing showers and thunderstorms on.</summary>
/// <param name="Celsius">The air's temperature without the day's warmth.</param>
/// <param name="AboveCelsius">The temperature at the ground the column over it stands on.</param>
/// <param name="AloftKelvin">What storms have already warmed that column by.</param>
internal sealed record ConvectionPlace(double Celsius, double DayKelvin, double VapourGramsPerKg, double AboveCelsius, double AloftKelvin = 0,
    double SeaShare = 0, double WaterCelsius = 0, double LiftMps = 0, double SteerMps = 8, bool Sunny = true)
{
    public const double Sea = 101325;
    public const double Grams = 1000;

    private const double GroundWindMps = 4;
    private const double Tropics = 0;
    private const double LatitudeDegrees = 45;
    private const double StretchSeconds = 3 * 3600;
    private static readonly Sunshine Day = new(Watts: 800, MeanWatts: 300, DarkShare: 0.5);
    private static readonly Sunshine Night = Day with { Watts = 0 };

    public static readonly ConvectionConfig Config = Fixtures.Config().Convection;
    public static readonly Column Overhead = new(Config.Column);
    public static readonly Globe World = new(_ => LatitudeDegrees, Fixtures.BlockMetres);

    /// <summary>Thunderstorm weather in midlatitudes: 28 °C and humid by afternoon, the day having warmed the air 5 K.</summary>
    public static readonly ConvectionPlace MuggyAfternoon = new(Celsius: 23, DayKelvin: 5, VapourGramsPerKg: 14, AboveCelsius: 23);

    /// <summary>43 °C with a tenth of the vapour that air could hold.</summary>
    public static readonly ConvectionPlace DesertAfternoon = new(Celsius: 34, DayKelvin: 9, VapourGramsPerKg: 5, AboveCelsius: 34);

    /// <summary>Air that came off a frozen land at 2 °C and has taken warmth and water from a sea of 12 °C.</summary>
    public static readonly ConvectionPlace PolarAirOverWarmSea =
        new(Celsius: 8, DayKelvin: 0, VapourGramsPerKg: 5.5, AboveCelsius: 2, SeaShare: 1, WaterCelsius: 12);

    private static readonly AirConfig Air = Fixtures.Config().Air;

    private double Humidity => VapourGramsPerKg / Grams;

    public Convection Convection() => new(Config, Air, Overhead,
        airAt: (_, _, _) => new AirState(Celsius, DayKelvin, Humidity, AboveCelsius, AloftKelvin, LiftedMetres: 0, RainedKgPerKg: 0, UsualCelsius: Celsius),
        sea: new OpenSea(Air, Fixtures.Config().Lows.Surface.Ratio),
        ground: new Ground(Air, (_, _, _) => DayKelvin, (_, _) => Sunny ? Day : Night, Fixtures.HoursPerDay),
        seaShare: (_, _) => SeaShare,
        waterCelsius: (_, _, _) => WaterCelsius,
        tropics: (_, _) => Tropics,
        lift: (_, _, _) => LiftMps,
        steering: (_, _, _) => (SteerMps, 0),
        surfaceWind: (_, _, _) => (GroundWindMps, 0));

    /// <summary>An air that has come here as this place has it, fed on by its storms for three hours.</summary>
    public (Air Air, Rain Rain) AfterStorms()
    {
        var (air, rain) = (new Air(AboveCelsius, Humidity), new Rain(Air));
        air.Follow(Celsius, share: 1);
        air.Stir(DayKelvin, share: 1);
        var under = new Surface(LandCelsius: Celsius, WaterCelsius, Wetness: 1, SeaShare);
        Convection().Meet(air, new AirStep(X: 0, Z: 0, Hours: 0, GroundWindMps, WindZ: 0, StretchSeconds, under, ConvergeMps: LiftMps, ClimbMps: 0, GlideMps: 0), rain);
        return (air, rain);
    }

    public Food Food() => Convection().At(x: 0, z: 0, hours: 0);

    public CellLife Life() => new(Config, Air, World, Convection());

    /// <param name="renewal">The seed's draw, 0 the luckiest, against how many storms the square hosts.</param>
    /// <param name="kept">The draw that keeps a chain of several cells, 0 for certain.</param>
    public CellChain? Chain(double renewal = 0, double kept = 0) => Lived(renewal, kept).Chain;

    /// <summary>How many storms a square of such air hosts in an hour.</summary>
    public double Hosts() => Lived(renewal: 0, kept: 0).Hosts;

    public ConvectiveCell Cell() => Life().Cell(Food(), x: 0, z: 0, hours: 0);

    public ConvectiveCells Cells(long seed = 42) => new(Config, seed, World, Life());

    private (CellChain? Chain, double Hosts) Lived(double renewal, double kept) =>
        Life().Live((0, 0, 0, 0), x: 0, z: 0, bornHours: 0, calmRadians: 0, renewal, kept);
}
