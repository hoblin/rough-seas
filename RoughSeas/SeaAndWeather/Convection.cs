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
    public double SquallRiseMps;
    public double SeedKm;
    public double CalmShearMps;
    public double WarmestCelsius;
    public double SlotHours;
    public double LongestLifeHours;
    public double FastestMps;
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
public class Convection(ConvectionConfig config, AirConfig air, Column column, Func<double, double, double, AirSample> airAt,
    Func<double, double, double, double> usualCelsius, Func<double, double, double> seaShare, Func<double, double, double, double> waterCelsius,
    Func<double, double, double, double> daytimeCelsius, Func<double, double, double, double> tropics, Func<double, double, double, double> lift,
    Func<double, double, double, (double X, double Z)> steering, Func<double, double, double, (double X, double Z)> surfaceWind)
{
    private const double SecondsPerHour = 3600;

    public Column Column => column;

    /// <summary>The sounding alone: the air at the ground over its land, heated by the day, and over its sea, at the water's temperature.</summary>
    public (Sounding Sounding, double ColumnCelsius, double Humidity, double SeaShare) Sounding(double x, double z, double hours)
    {
        var sample = airAt(x, z, hours);
        var columnCelsius = usualCelsius(x, z, hours) + sample.WarmthCelsius;
        var share = seaShare(x, z);
        var parcel = share * waterCelsius(x, z, hours) + (1 - share) * (columnCelsius + daytimeCelsius(x, z, hours));
        var humidity = Math.Min(sample.Humidity, Moisture.Saturation(parcel, air.SurfacePascals));
        return (column.Lift(parcel, humidity, air.SurfacePascals, columnCelsius, sample.Humidity, tropics(x, z, hours)), columnCelsius, humidity, share);
    }

    public Food At(double x, double z, double hours)
    {
        var (sounding, columnCelsius, humidity, share) = Sounding(x, z, hours);
        if (!sounding.Deep) return new Food(sounding, columnCelsius, humidity, 0, 0, 0, 0, 0, 0, share, 0);
        var up = lift(x, z, hours);
        var (steerX, steerZ) = steering(x, z, hours);
        var (windX, windZ) = surfaceWind(x, z, hours);
        var rebuild = Rebuilding(x, z, hours, up, Math.Sqrt(windX * windX + windZ * windZ), columnCelsius, share);
        return new Food(sounding, columnCelsius, humidity, up, config.Trigger.Kelvin(up, sounding.LclMetres), steerX, steerZ, steerX - windX, steerZ - windZ, share, rebuild);
    }

    /// <summary>
    /// The column's destabilising, K an hour: the troposphere cooling to space, the large-scale lift cooling it
    /// adiabatically against the standard lapse rate, the day heating the land's surface air, and a warmer sea heating
    /// the air over it by the bulk transfer; sinking air takes it away.
    /// </summary>
    private double Rebuilding(double x, double z, double hours, double up, double windMps, double columnCelsius, double share)
    {
        var radiative = air.RadiativeCoolingKelvinPerDay / 24;
        var lifted = up * (Moisture.DryLapse - config.Column.LapseKelvinPerKm / 1000) * SecondsPerHour;
        var sun = Math.Max(0, daytimeCelsius(x, z, hours) - daytimeCelsius(x, z, hours - 1));
        var sea = air.SeaTransfer * windMps * Math.Max(0, waterCelsius(x, z, hours) - columnCelsius) / air.BoundaryLayerMetres * SecondsPerHour;
        return radiative + lifted + (1 - share) * sun + share * sea;
    }
}
