using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>What an air offers a shower or a thunderstorm to grow on.</summary>
/// <param name="AirCelsius">The air's temperature, which a gust front runs into.</param>
/// <param name="LayerPascals">The weight of the air storms draw on, the friction layer, Pa.</param>
/// <param name="Humidity">Its specific humidity, kg/kg.</param>
/// <param name="TriggerKelvin">The kick the large-scale lift gives a parcel at its cloud base (Kain 2004).</param>
/// <param name="Stirring">Whether the ground or the sea sends thermals up through it.</param>
public readonly record struct Food(Sounding Sounding, double AirCelsius, double LayerPascals, double Humidity, double SeaShare, double LiftMps, double TriggerKelvin,
    bool Stirring)
{
    /// <summary>The wind a storm moves with, m/s toward east.</summary>
    public double SteerX { get; init; }

    public double SteerZ { get; init; }

    /// <summary>The vapour a storm's cloud condenses out of the air, kg/kg.</summary>
    public double CondensedHumidity { get; init; }

    /// <summary>How many storms an hour the air feeds, each on the air it draws in: as many as would spend its buoyancy, but no more than its water feeds, since each leaves less for the next.</summary>
    public double StormsPerHour { get; init; }

    /// <summary>
    /// Whether air from the ground, kicked by the lift, reaches its cloud base warmer than the air there and so rises on to
    /// where it is buoyant. Without thermals it lies among air as warm as itself, and only the lift can raise it.
    /// </summary>
    public bool Triggered => Sounding.Deep && (Stirring ? Sounding.LclExcessKelvin + TriggerKelvin >= 0 : Math.Min(0, Sounding.LclExcessKelvin) + TriggerKelvin > 0);

    /// <summary>Whether what rises is shallow convection, a field of small cumulus rather than a storm: set off, but its cloud no deeper than deep convection's least.</summary>
    public bool Shallow(double deepPascals) => Triggered && Sounding.LclPascals - Sounding.ElPascals <= deepPascals;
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
    public double WarmestCelsius;
    public double SlotHours;
    public double LongestLifeHours;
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
/// it to rest by the heat of their rain, as far as its water feeds them. The rain a player meets, the water the air loses
/// and the heat its column gains are the same rain, but for the lift that kicks it off, which the air's way reads coarser.
/// </summary>
public class Convection(ConvectionConfig config, AirConfig air, Column column, AirLevels levels, Func<double, double, double, AirState> airAt, OpenSea sea, Ground ground,
    Func<double, double, double> seaShare, Func<double, double, double, double> waterCelsius, Func<double, double, double> tropics,
    Func<double, double, double, double> lift,
    Func<double, double, double, (double X, double Z)> steering)
{
    private const double SecondsPerHour = 3600;
    private const double MostlySea = 0.5;

    public Column Column => column;

    /// <summary>The wind a storm here moves with, m/s.</summary>
    public (double X, double Z) Steering(double x, double z, double hours) => steering(x, z, hours);

    /// <summary>The air at a place lifted through the column over it.</summary>
    public Sounding Sounding(double x, double z, double hours)
    {
        var here = airAt(x, z, hours);
        return Lifted(here, here.Upper(levels));
    }

    /// <summary>The sounding of the shallow cumulus thermals raise here, if they do.</summary>
    public Sounding? ShallowCumulus(double x, double z, double hours) => At(x, z, hours) is var food && food.Shallow(config.DeepPascals) ? food.Sounding : null;

    public Food At(double x, double z, double hours)
    {
        var here = airAt(x, z, hours);
        var share = seaShare(x, z);
        var food = Offered(here, x, z, hours, share, waterCelsius(x, z, hours), lift(x, z, hours));
        if (!food.Sounding.Deep) return food;
        var (steerX, steerZ) = steering(x, z, hours);
        return food with { SteerX = steerX, SteerZ = steerZ };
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
        // A conscious simplification: only the water storms rain leaves the air; what they condense and don't rain stays as
        // vapour below, where a real storm throws it up into an anvil. No layer stands at the top of the troposphere to take
        // it: that would need a wind of its own and cirrus, which vanilla can't draw.
        var rained = met.TakeBelow(food.CondensedHumidity * config.PrecipitationEfficiency * storms * food.LayerPascals / Moisture.Gravity, air.BoundaryLayerMetres);
        rain.Receive(rained);
        met.Upper.Heat(Moisture.LatentHeat * rained, food.Sounding.LclExcessKelvin, tropics(step.Z, step.Hours));
    }

    private Food Offered(in AirState here, double x, double z, double hours, double share, double water, double up)
    {
        var over = here.Upper(levels);
        var sounding = Lifted(here, over);
        var layer = sounding.SurfacePascals - over.PascalsAt(air.BoundaryLayerMetres);
        var food = new Food(sounding, here.WarmCelsius, layer, here.Humidity, share, up, config.Trigger.Kelvin(up, sounding.LclMetres),
            Stirs(here, x, z, hours, share, water));
        if (!food.Triggered || food.Shallow(config.DeepPascals)) return food;
        var cloud = sounding.LclPascals - sounding.ElPascals;
        var condensed = sounding.Condensed(here.Humidity);
        var stabilises = Moisture.LatentHeat * config.PrecipitationEfficiency * condensed * layer / (Moisture.SpecificHeat * cloud);
        var cloudKelvin = Moisture.Kelvin + (sounding.BaseCelsius + sounding.TopCelsius) / 2;
        var warmerThanColumn = sounding.Cape * cloudKelvin / (Moisture.Gravity * (sounding.ElMetres - sounding.LclMetres));
        var spentInAStretch = 1 - Math.Exp(-air.StepHours / config.AdjustmentHours);
        var wanted = warmerThanColumn / stabilises * spentInAStretch;
        var fed = (1 - Math.Exp(-wanted * config.PrecipitationEfficiency)) / config.PrecipitationEfficiency;
        return food with { CondensedHumidity = condensed, StormsPerHour = fed / air.StepHours };
    }

    private Sounding Lifted(in AirState here, UpperAir over) => column.Lift(new SurfaceAir(here.WarmCelsius, here.Humidity), over);

    /// <summary>Whether what lies under an air on a stretch of its way stirs it from below, the sea or the ground: unstirred, the surface cools it from below and it lies stable.</summary>
    public bool Stirs(in AirState here, in AirStep step) => Stirs(here, step.X, step.Z, step.Hours, step.Under.SeaShare, step.Under.WaterCelsius);

    private bool Stirs(in AirState here, double x, double z, double hours, double share, double water) =>
        share >= MostlySea ? sea.Stirs(here, water) : ground.Stirs(here, x, z, hours);
}
