using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

/// <summary>A place whose air, ground and wind are the same everywhere, for growing showers and thunderstorms on.</summary>
internal sealed record ConvectionPlace(double ColumnCelsius = 23, double Humidity = 0.014, double SeaShare = 0, double WaterCelsius = 20,
    double LiftMps = 0.01, double SteerX = 8, double SteerZ = 0, double WindX = 4, double WindZ = 0, Func<double, double>? Daytime = null,
    double MoisteningPerBlock = 0, double WarmingPerBlock = 0, double EvaporatingKelvin = 0)
{
    public const double Sea = 101325;

    public static readonly ConvectionConfig Config = Fixtures.Config().Convection;
    public static readonly Column Overhead = new(Config.Column);
    public static readonly Globe World = new(_ => 45, Fixtures.BlockMetres);

    /// <summary>A summer afternoon over land: the day warms the surface air 5 K over the column, a kelvin more each hour.</summary>
    public static readonly ConvectionPlace MuggyAfternoon = new();

    private Func<double, double> Day => Daytime ?? (hours => 5 + hours);

    public Convection Convection() => new(Config, Fixtures.Config().Air, Overhead, World,
        (x, _, _) => new AirSample(0, Humidity + MoisteningPerBlock * x), (x, _, _) => ColumnCelsius + WarmingPerBlock * x, (_, _) => SeaShare,
        (x, _, _) => WaterCelsius + WarmingPerBlock * x, (_, _, hours) => new DaysHeat(Day(hours), Day(hours) + EvaporatingKelvin),(_, _, _) => 0, (_, _, _) => LiftMps, (_, _, _) => (SteerX, SteerZ), (_, _, _) => (WindX, WindZ));

    public CellLife Life() => new(Config, Fixtures.Config().Air, World, Convection());

    public CellChain? Chain(double renewal = 0, double kept = 0) => Life().Live((0, 0, 0, 0), 0, 0, 0, 0, renewal, kept).Chain;

    public ConvectiveCell Cell() => Life().Cell(Convection().At(0, 0, 0), 0, 0, 0);

    public ConvectiveCells Cells(long seed = 42) => new(Config, seed, World, Life());
}
