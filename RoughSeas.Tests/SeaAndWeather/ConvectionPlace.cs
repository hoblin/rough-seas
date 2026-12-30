using RoughSeas.Climate;
using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

/// <summary>A place whose air, ground and wind are the same everywhere, for growing showers and thunderstorms on.</summary>
/// <param name="Celsius">The lower air's temperature without the day's warmth.</param>
/// <param name="AboveCelsius">The temperature at the ground the upper air's column stands on by the standard lapse.</param>
/// <param name="AloftKelvin">What storms have already warmed that column by, on the mean over its troposphere.</param>
internal sealed record ConvectionPlace(double Celsius, double DayKelvin, double VapourGramsPerKg, double AboveCelsius, double AloftKelvin = 0,
    double SeaShare = 0, double WaterCelsius = 0, double LiftMps = 0, double SteerMps = 8, bool Sunny = true, double Tropics = 0, double SteerMpsPerBlockSouth = 0)
{
    public const double Sea = 101325;
    public const double Grams = 1000;

    private const double GroundWindMps = 4;
    private const double LatitudeDegrees = 45;
    private const double StretchSeconds = 3 * 3600;
    private static readonly Sunshine Day = new(Watts: 800, MeanWatts: 300, DarkShare: 0.5);
    private static readonly Sunshine Night = Day with { Watts = 0 };

    public static readonly ConvectionConfig Config = Fixtures.Config().Convection;
    public static readonly Column Overhead = new(Config.Column);
    public static readonly Globe World = new(_ => LatitudeDegrees, Fixtures.BlockMetres);

    private static readonly AirConfig AirConfig = Fixtures.Config().Air;

    public static readonly AirLevels Levels = new(Overhead, AirConfig.SigmaStep, AirConfig.TopSigma, AirConfig.Drops);

    /// <summary>Thunderstorm weather in midlatitudes: 28 °C and humid by afternoon, the day having warmed the air 5 K.</summary>
    public static readonly ConvectionPlace MuggyAfternoon = new(Celsius: 23, DayKelvin: 5, VapourGramsPerKg: 14, AboveCelsius: 23);

    /// <summary>43 °C with a tenth of the vapour that air could hold.</summary>
    public static readonly ConvectionPlace DesertAfternoon = new(Celsius: 34, DayKelvin: 9, VapourGramsPerKg: 5, AboveCelsius: 34);

    /// <summary>Air that came off a frozen land at 2 °C and has taken warmth and water from a sea of 12 °C.</summary>
    public static readonly ConvectionPlace PolarAirOverWarmSea =
        new(Celsius: 8, DayKelvin: 0, VapourGramsPerKg: 5.5, AboveCelsius: 2, SeaShare: 1, WaterCelsius: 12);

    public double Humidity => VapourGramsPerKg / Grams;

    /// <summary>
    /// A new upper air over the sea's pressure: its column by the standard lapse from a temperature at the ground, as humid as
    /// so much of saturation, its foot at a height, and warmed on the mean over its troposphere by storms' heat.
    /// </summary>
    public static UpperAir Aloft(double celsius, double share, double footMetres, double aloftKelvin = 0, double tropics = 0)
    {
        var upper = UpperAir.Start(Levels, Sea, celsius, share, footMetres);
        var troposphereKg = (upper.FootPascals - upper.PascalsAt(Overhead.Tropopause(tropics))) / Moisture.Gravity;
        upper.Heat(Moisture.SpecificHeat * aloftKelvin * troposphereKg, footShortKelvin: 0, tropics);
        return upper;
    }

    /// <summary>A lower air under a new upper air that stands on it at its cloud base.</summary>
    public static Air Over(LowerAir lower, UpperAir upper)
    {
        upper.Stand(Sea, lower);
        return new Air(lower, upper);
    }

    /// <summary>The air this place has: its lower air under a column as humid for its own warmth as the lower air is for its own.</summary>
    public Air Air()
    {
        var lower = new LowerAir(Celsius, Humidity, DayKelvin);
        var share = Math.Min(1, Humidity / Moisture.Saturation(AboveCelsius, Sea));
        return Over(lower, Aloft(AboveCelsius, share, lower.Metres(Sea, double.PositiveInfinity), AloftKelvin, Tropics));
    }

    public Convection Convection()
    {
        var here = AirState.Of(Air()) with { UsualCelsius = Celsius };
        return new(Config, AirConfig, Overhead, Levels,
            airAt: (_, _, _) => here,
            sea: new OpenSea(AirConfig, Fixtures.Config().Lows.Surface.Ratio),
            ground: new Ground(AirConfig, (_, _, _) => DayKelvin, (_, _) => Sunny ? Day : Night),
            seaShare: (_, _) => SeaShare,
            waterCelsius: (_, _, _) => WaterCelsius,
            tropics: (_, _) => Tropics,
            lift: (_, _, _) => LiftMps,
            steering: (_, z, _) => (SteerMps + SteerMpsPerBlockSouth * z, 0));
    }

    /// <summary>The air this place has, fed on by its storms for three hours.</summary>
    public (Air Air, Rain Rain) AfterStorms()
    {
        var (air, rain) = (Air(), new Rain(AirConfig));
        var under = new Surface(LandCelsius: Celsius, WaterCelsius, Wetness: 1, SeaShare);
        Convection().Meet(air, new AirStep(X: 0, Z: 0, Hours: 0, GroundWindMps, WindZ: 0, StretchSeconds, under, ConvergeMps: LiftMps, ClimbMps: 0, GlideMps: 0), rain);
        return (air, rain);
    }

    public Food Food() => Convection().At(x: 0, z: 0, hours: 0);

    public CellLife Life() => new(Config, AirConfig, World, Convection());

    public ConvectiveCell Cell() => Life().Cell(Food(), x: 0, z: 0, hours: 0);

    public ConvectiveStorms Storms(long seed = 42) => new(Config, seed, World, Life());
}
