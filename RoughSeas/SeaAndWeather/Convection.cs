using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What a place offers a shower or a thunderstorm to grow on: its sounding, the large-scale lift that may set the
/// parcel off, and the wind that carries it.
/// </summary>
/// <param name="Humidity">The surface air's specific humidity, kg/kg.</param>
/// <param name="TriggerKelvin">The kick the large-scale lift gives a parcel at its cloud base (Kain 2004).</param>
/// <param name="SteerX">The wind a storm moves with, m/s toward east.</param>
/// <param name="ShearX">That wind less the wind at 10 m, m/s toward east.</param>
/// <param name="RebuildKelvinPerHour">How fast the weather here rebuilds the instability a storm takes away, as a cooling of the column against its surface air.</param>
public readonly record struct Food(
    Sounding Sounding,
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

/// <summary>What the day has given the lowest air over land since the hour its swing passes nought, K.</summary>
/// <param name="Celsius">The warmth it gave here.</param>
/// <param name="DryGroundCelsius">The warmth it would give over bone-dry ground, which spends all of the sun's heat on the air.</param>
public readonly record struct DaysHeat(double Celsius, double DryGroundCelsius)
{
    /// <summary>The vapour the ground gave the air with the rest of that heat, kg/kg: what doesn't warm the air evaporates water, c_p ΔT = L Δq.</summary>
    public double Vapour => Math.Max(0, DryGroundCelsius - Celsius) * Moisture.SpecificHeat / Moisture.LatentHeat;
}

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

    /// <summary>δT = k (w − c)^⅓, c = c₀ min(1, z_LCL / z₀), negative where the air sinks or rises slower than c (Kain 2004, eq. 1).</summary>
    public double Kelvin(double liftMps, double lclMetres)
    {
        var excess = liftMps - ThresholdMps * Math.Min(1, lclMetres / ThresholdLclMetres);
        return KelvinPerCubeRootMps * Math.Cbrt(excess);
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

/// <summary>Reads the food a place offers: the surface air over its ground or sea against the column of the air above it.</summary>
public class Convection(ConvectionConfig config, AirConfig air, Column column, Globe globe, Func<double, double, double, AirSample> airAt,
    Func<double, double, double, double> usualCelsius, Func<double, double, double> seaShare, Func<double, double, double, double> waterCelsius,
    Func<double, double, double, DaysHeat> daysHeat, Func<double, double, double, double> tropics, Func<double, double, double, double> lift,
    Func<double, double, double, (double X, double Z)> steering, Func<double, double, double, (double X, double Z)> surfaceWind)
{
    private const double SecondsPerHour = 3600;

    public Column Column => column;

    /// <summary>The wind a storm here moves with, m/s.</summary>
    public (double X, double Z) Steering(double x, double z, double hours) => steering(x, z, hours);

    /// <summary>The sounding alone: the air at the ground over its land, heated by the day, and over its sea, at the water's temperature.</summary>
    public (Sounding Sounding, double ColumnCelsius, double Humidity, double SeaShare) Sounding(double x, double z, double hours)
    {
        var parcel = Parcel(x, z, hours);
        return (column.Lift(parcel.Celsius, parcel.Humidity, air.SurfacePascals, parcel.ColumnCelsius, parcel.ColumnHumidity, tropics(x, z, hours)),
            parcel.ColumnCelsius, parcel.Humidity, parcel.SeaShare);
    }

    public Food At(double x, double z, double hours)
    {
        var (sounding, columnCelsius, humidity, share) = Sounding(x, z, hours);
        if (!sounding.Deep) return new Food(sounding, columnCelsius, humidity, 0, 0, 0, 0, 0, 0, share, 0);
        var up = lift(x, z, hours);
        var (steerX, steerZ) = steering(x, z, hours);
        var (windX, windZ) = surfaceWind(x, z, hours);
        var rebuild = Rebuilding(x, z, hours, windX, windZ, sounding, columnCelsius, humidity);
        return new Food(sounding, columnCelsius, humidity, up, config.Trigger.Kelvin(up, sounding.LclMetres), steerX, steerZ, steerX - windX, steerZ - windZ, share, rebuild);
    }

    private (double Celsius, double Humidity, double ColumnCelsius, double ColumnHumidity, double SeaShare) Parcel(double x, double z, double hours)
    {
        var sample = airAt(x, z, hours);
        var columnCelsius = usualCelsius(x, z, hours) + sample.WarmthCelsius;
        var share = seaShare(x, z);
        var heat = daysHeat(x, z, hours);
        var celsius = share * waterCelsius(x, z, hours) + (1 - share) * (columnCelsius + heat.Celsius);
        var humidity = sample.Humidity + (1 - share) * heat.Vapour;
        return (celsius, Math.Min(humidity, Moisture.Saturation(celsius, air.SurfacePascals)), columnCelsius, sample.Humidity, share);
    }

    /// <summary>
    /// The column's destabilising, K of the cloud's depth an hour (Arakawa and Schubert 1974): the troposphere cooling to
    /// space, and the moist static energy the surface air has gained over the last hour on its way, as heat or as vapour,
    /// spread from the boundary layer it warms over the depth of the cloud. Air cooling or drying takes it away. What rising
    /// air condenses falls as the large weather's rain.
    /// </summary>
    private double Rebuilding(double x, double z, double hours, double windX, double windZ, Sounding sounding, double columnCelsius, double humidity)
    {
        var radiative = air.RadiativeCoolingKelvinPerDay / 24;
        var before = Parcel(x - globe.Blocks(windX * SecondsPerHour), z - globe.Blocks(windZ * SecondsPerHour), hours - 1);
        var gained = sounding.ParcelCelsius - before.Celsius
                     + Moisture.LatentHeat / Moisture.SpecificHeat * (humidity - before.Humidity);
        var layer = sounding.SurfacePascals - column.Pascals(sounding.SurfacePascals, columnCelsius, air.BoundaryLayerMetres);
        return radiative + gained * layer / (sounding.LclPascals - sounding.ElPascals);
    }
}
