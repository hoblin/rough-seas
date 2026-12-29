using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What an air offers a shower or a thunderstorm to grow on.</summary>
/// <param name="AirCelsius">The air's temperature, which a gust front runs into.</param>
/// <param name="ColumnCelsius">The temperature at the ground the column over it stands on.</param>
/// <param name="Humidity">Its specific humidity, kg/kg.</param>
/// <param name="TriggerKelvin">The kick the large-scale lift gives a parcel at its cloud base (Kain 2004).</param>
/// <param name="Stirring">Whether the ground or the sea sends thermals up through it.</param>
public readonly record struct Food(Sounding Sounding, double AirCelsius, double ColumnCelsius, double Humidity, double SeaShare, double LiftMps, double TriggerKelvin,
    bool Stirring)
{
    /// <summary>The wind a storm moves with, m/s toward east.</summary>
    public double SteerX { get; init; }

    public double SteerZ { get; init; }

    /// <summary>That wind less the wind at 10 m.</summary>
    public double ShearX { get; init; }

    public double ShearZ { get; init; }

    /// <summary>The vapour a storm's cloud condenses out of the air, kg/kg.</summary>
    public double CondensedHumidity { get; init; }

    /// <summary>How much the heat of a storm's rain warms the column over the air it feeds on.</summary>
    public double StabilisesKelvin { get; init; }

    /// <summary>How many storms an hour the air feeds, each on the air it draws in.</summary>
    public double StormsPerHour { get; init; }

    /// <summary>
    /// Whether air from the ground, kicked by the lift, reaches its cloud base warmer than the air there and so rises on to
    /// where it is buoyant. Without thermals it lies among air as warm as itself, and only the lift can raise it.
    /// </summary>
    public bool Triggered => Sounding.Deep && (Stirring ? Sounding.LclExcessKelvin + TriggerKelvin >= 0 : Math.Min(0, Sounding.LclExcessKelvin) + TriggerKelvin > 0);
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
    public double AdjustmentHours;
    public MergingLaw Merging = new();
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

/// <summary>
/// What showers and thunderstorms make of the air: the food it offers them, and what they draw out of it. They spend its
/// buoyancy within an adjustment time (Betts and Miller 1986), so while they can grow, as many do as bring the column over
/// it to rest by the heat of their rain, and that rain is water they take from the air.
/// </summary>
public class Convection(ConvectionConfig config, AirConfig air, Column column, Func<double, double, double, AirState> airAt, OpenSea sea, Ground ground,
    Func<double, double, double> seaShare, Func<double, double, double, double> waterCelsius, Func<double, double, double> tropics,
    Func<double, double, double, double> lift,
    Func<double, double, double, (double X, double Z)> steering, Func<double, double, double, (double X, double Z)> surfaceWind)
{
    private const double SecondsPerHour = 3600;
    private const double MostlySea = 0.5;

    public Column Column => column;

    /// <summary>The wind a storm here moves with, m/s.</summary>
    public (double X, double Z) Steering(double x, double z, double hours) => steering(x, z, hours);

    /// <summary>The air at a place lifted through the column over it.</summary>
    public Sounding Sounding(double x, double z, double hours) => Lifted(airAt(x, z, hours), z, hours);

    public Food At(double x, double z, double hours)
    {
        var here = airAt(x, z, hours);
        var share = seaShare(x, z);
        var food = Offered(here, x, z, hours, share, waterCelsius(x, z, hours), lift(x, z, hours));
        if (!food.Sounding.Deep) return food;
        var (steerX, steerZ) = steering(x, z, hours);
        var (windX, windZ) = surfaceWind(x, z, hours);
        return food with { SteerX = steerX, SteerZ = steerZ, ShearX = steerX - windX, ShearZ = steerZ - windZ };
    }

    /// <summary>Lets the storms of a stretch feed on an air: their rain's heat goes to the column over it, and their rain's water to the rain.</summary>
    public void Meet(Air met, in AirStep step, Rain rain)
    {
        var here = AirState.Of(met);
        var (share, water) = (step.Under.SeaShare, step.Under.WaterCelsius);
        if (step.RisingMps <= 0 && !Stirs(here, step.X, step.Z, step.Hours, share, water)) return;
        var food = Offered(here, step.X, step.Z, step.Hours, share, water, step.RisingMps);
        if (food.StormsPerHour <= 0) return;
        var storms = food.StormsPerHour * step.Seconds / SecondsPerHour;
        met.WarmAbove(storms * food.StabilisesKelvin);
        rain.Receive(met.Take(food.CondensedHumidity * (1 - Math.Exp(-storms * config.PrecipitationEfficiency))));
    }

    private Food Offered(in AirState here, double x, double z, double hours, double share, double water, double up)
    {
        var sounding = Lifted(here, z, hours);
        var food = new Food(sounding, here.WarmCelsius, here.AboveCelsius, here.Humidity, share, up, config.Trigger.Kelvin(up, sounding.LclMetres),
            Stirs(here, x, z, hours, share, water));
        if (!food.Triggered || sounding.LclPascals - sounding.ElPascals <= config.DeepPascals) return food;
        var cloud = sounding.LclPascals - sounding.ElPascals;
        var layer = sounding.SurfacePascals - column.Pascals(sounding.SurfacePascals, here.AboveCelsius, air.BoundaryLayerMetres);
        var condensed = Math.Max(0, here.Humidity - Moisture.Saturation(sounding.TopCelsius, sounding.ElPascals));
        var stabilises = Moisture.LatentHeat * config.PrecipitationEfficiency * condensed * layer / (Moisture.SpecificHeat * cloud);
        var baseCelsius = sounding.ParcelCelsius - Moisture.DryLapse * sounding.LclMetres;
        var cloudKelvin = Moisture.Kelvin + (baseCelsius + sounding.TopCelsius) / 2;
        var warmerThanColumn = sounding.Cape * cloudKelvin / (Moisture.Gravity * (sounding.ElMetres - sounding.LclMetres));
        var spentInAStretch = 1 - Math.Exp(-air.StepHours / config.AdjustmentHours);
        return food with { CondensedHumidity = condensed, StabilisesKelvin = stabilises, StormsPerHour = warmerThanColumn / stabilises * spentInAStretch / air.StepHours };
    }

    private Sounding Lifted(in AirState here, double z, double hours) =>
        column.Lift(new SurfaceAir(here.WarmCelsius, here.Humidity), air.SurfacePascals, here.AboveCelsius, here.AloftKelvin, tropics(z, hours));

    private bool Stirs(in AirState here, double x, double z, double hours, double share, double water) =>
        share >= MostlySea ? sea.Stirs(here, water) : ground.Stirs(here, x, z, hours);
}
