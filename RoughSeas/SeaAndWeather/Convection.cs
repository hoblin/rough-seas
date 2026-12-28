using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What a place offers a shower or a thunderstorm to grow on: its sounding, the large-scale lift that may set the
/// parcel off, and the wind that carries it.
/// </summary>
/// <param name="AirCelsius">The lowest air's temperature, with the day's warmth over land: the air a gust front runs into.</param>
/// <param name="ColumnCelsius">That air's temperature without the day's warmth, which the column above it stands on.</param>
/// <param name="Humidity">The parcel's specific humidity, kg/kg.</param>
/// <param name="TriggerKelvin">The kick the large-scale lift gives a parcel at its cloud base (Kain 2004).</param>
/// <param name="SteerX">The wind a storm moves with, m/s toward east.</param>
/// <param name="ShearX">That wind less the wind at 10 m, m/s toward east.</param>
/// <param name="RebuildKelvinPerHour">How fast the weather here rebuilds the instability a storm takes away, as a cooling of the column against its surface air.</param>
public readonly record struct Food(
    Sounding Sounding,
    double AirCelsius,
    double ColumnCelsius,
    double Humidity,
    double LiftMps,
    double TriggerKelvin,
    double SteerX,
    double SteerZ,
    double ShearX,
    double ShearZ,
    double SeaShare,
    double RebuildKelvinPerHour)
{
    /// <summary>Whether the parcel, kicked by the lift, is warmer than the column at its cloud base and so rises on to where it is buoyant.</summary>
    public bool Triggered => Sounding.Deep && Sounding.LclExcessKelvin + TriggerKelvin >= 0;
}

/// <summary>Where the air that reaches a place goes: its wind and its large-scale rising, m/s.</summary>
public readonly record struct AirFlow(double WindX, double WindZ, double UpMps);

public class ConvectionConfig
{
    public SoundingConfig Column = new();
    public TriggerLaw Trigger = new();
    public double UpdraftShare;
    public double DowndraftShare;
    public double AspectRatio;
    public double DropMps;
    public double PrecipitationEfficiency;
    public GustFrontLaw GustFront = new();
    public FlashLaw Lightning = new();
    public double DeepPascals;
    public double SquallRiseMps;
    public double SeedKm;
    public double CalmShearMps;
    public double WarmestCelsius;
    public double SlotHours;
    public double LongestLifeHours;
    public double PropagationMps;
    public double SteeringMetres;
}

public class TriggerLaw
{
    public double KelvinPerCubeRootMps;
    public double ThresholdMps;
    public double ThresholdLclMetres;

    /// <summary>δT = k (w − c)^⅓, c = c₀ min(1, z_LCL / z₀), nothing where the air sinks or rises slower than c (Kain 2004, eq. 1).</summary>
    public double Kelvin(double liftMps, double lclMetres)
    {
        var excess = liftMps - ThresholdMps * Math.Min(1, lclMetres / ThresholdLclMetres);
        return KelvinPerCubeRootMps * Math.Cbrt(Math.Max(0, excess));
    }
}

public class GustFrontLaw
{
    public double SpeedConstant;
    public double DepthConstant;
}

public class FlashLaw
{
    public double ContinentalFactor;
    public double ContinentalPower;
    public double MarineFactor;
    public double MarinePower;
    public double[] IntraCloudPerGround = [];
    public double LeastColdKm;
    public double MostColdKm;

    /// <summary>Flashes a minute from a cloud whose top stands at this height, over land and sea mixed by the share of sea.</summary>
    public double PerMinute(double topKm, double seaShare) =>
        (1 - seaShare) * ContinentalFactor * Math.Pow(topKm, ContinentalPower) + seaShare * MarineFactor * Math.Pow(topKm, MarinePower);

    /// <summary>The share of flashes that strike the ground, from the depth of the cloud above the freezing level (Price and Rind 1993).</summary>
    public double GroundShare(double coldKm)
    {
        var depth = Math.Clamp(coldKm, LeastColdKm, MostColdKm);
        var ratio = 0.0;
        foreach (var coefficient in IntraCloudPerGround) ratio = ratio * depth + coefficient;
        return 1 / (ratio + 1);
    }
}

/// <summary>The air mixed through the lowest kilometre: with the day's warmth and vapour over land, and the temperature the column above it stands on.</summary>
public readonly record struct LowestAir(double Celsius, double Humidity, double ColumnCelsius, double SeaShare)
{
    public SurfaceAir Air => new(Celsius, Humidity);
}

/// <summary>Reads the food a place offers: the surface air over its ground or sea against the column of the air above it.</summary>
public class Convection(ConvectionConfig config, AirConfig air, Column column, Globe globe, Func<double, double, double, AirSample> airAt,
    Func<double, double, double, double> usualCelsius, Func<double, double, double> seaShare, Func<double, double, double, double> waterCelsius,
    Func<double, double, double, DaysHeat> daysHeat, Func<double, double, double> tropics, Func<double, double> tropicalCelsius,
    Func<double, double, double, double> lift, Func<double, double, double, AirFlow> flow,
    Func<double, double, double, (double X, double Z)> steering, Func<double, double, double, (double X, double Z)> surfaceWind)
{
    private const double SecondsPerHour = 3600;

    public Column Column => column;

    /// <summary>The wind a storm here moves with, m/s.</summary>
    public (double X, double Z) Steering(double x, double z, double hours) => steering(x, z, hours);

    /// <summary>The sounding alone: the lowest air lifted from over its land, and from over its sea at the water's temperature.</summary>
    public (Sounding Sounding, LowestAir Lowest, double Humidity) Sounding(double x, double z, double hours)
    {
        var lowest = Lowest(x, z, hours);
        var celsius = lowest.Celsius + lowest.SeaShare * (waterCelsius(x, z, hours) - lowest.ColumnCelsius);
        var parcel = new SurfaceAir(celsius, Math.Min(lowest.Humidity, Moisture.Saturation(celsius, air.SurfacePascals)));
        return (column.Lift(parcel, lowest.Air, air.SurfacePascals, lowest.ColumnCelsius, Tropical(hours), tropics(z, hours)), lowest, parcel.Humidity);
    }

    public Food At(double x, double z, double hours)
    {
        var (sounding, lowest, humidity) = Sounding(x, z, hours);
        if (!sounding.Deep) return new Food(sounding, lowest.Celsius, lowest.ColumnCelsius, humidity, 0, 0, 0, 0, 0, 0, lowest.SeaShare, 0);
        var up = lift(x, z, hours);
        var (steerX, steerZ) = steering(x, z, hours);
        var (windX, windZ) = surfaceWind(x, z, hours);
        return new Food(sounding, lowest.Celsius, lowest.ColumnCelsius, humidity, up, config.Trigger.Kelvin(up, sounding.LclMetres), steerX, steerZ,
            steerX - windX, steerZ - windZ, lowest.SeaShare, Rebuilding(x, z, hours, sounding, lowest, up));
    }

    private LowestAir Lowest(double x, double z, double hours)
    {
        var sample = airAt(x, z, hours);
        var columnCelsius = usualCelsius(x, z, hours) + sample.WarmthCelsius;
        var land = 1 - seaShare(x, z);
        var heat = daysHeat(x, z, hours);
        return new LowestAir(columnCelsius + land * heat.Celsius, sample.Humidity + land * heat.Vapour, columnCelsius, 1 - land);
    }

    /// <summary>The air whose ascent holds the tropics' upper air: the sea's, at the tropics' mean temperature.</summary>
    private SurfaceAir Tropical(double hours)
    {
        var celsius = tropicalCelsius(hours);
        return new SurfaceAir(celsius, config.Column.TropicalHumidityShare * Moisture.Saturation(celsius, air.SurfacePascals));
    }

    /// <summary>
    /// The column's destabilising, K of the cloud's depth an hour (Arakawa and Schubert 1974): the troposphere cooling to
    /// space less what its sinking warms it, and the moist static energy the lowest air has gained over the last hour on its
    /// way, as heat or as vapour, spread over the depth of the cloud. Air cooling or drying takes it away. The vapour rising
    /// air condensed is no loss: its heat stays in the column.
    /// </summary>
    private double Rebuilding(double x, double z, double hours, Sounding sounding, LowestAir lowest, double up)
    {
        var aloft = air.RadiativeCoolingKelvinPerDay / 24 + Math.Min(0, up) * SecondsPerHour * column.SinkingWarmsKelvinPerMetre;
        var way = flow(x, z, hours);
        var before = Lowest(x - globe.Blocks(way.WindX * SecondsPerHour), z - globe.Blocks(way.WindZ * SecondsPerHour), hours - 1);
        var condensed = lowest.Humidity * Math.Max(0, way.UpMps) * SecondsPerHour / air.BoundaryLayerMetres;
        var gained = lowest.Celsius - before.Celsius + Moisture.LatentHeat / Moisture.SpecificHeat * (lowest.Humidity - before.Humidity + condensed);
        var layer = sounding.SurfacePascals - column.Pascals(sounding.SurfacePascals, lowest.ColumnCelsius, air.BoundaryLayerMetres);
        return aloft + gained * layer / (sounding.LclPascals - sounding.ElPascals);
    }
}
