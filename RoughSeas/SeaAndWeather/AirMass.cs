using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

/// <summary>What lies under the air: how warm its land and its water are, how wet its ground, 0 to 1, and its share of sea.</summary>
public readonly record struct Surface(double LandCelsius, double WaterCelsius, double Wetness, double SeaShare)
{
    public double Celsius => SeaShare * WaterCelsius + (1 - SeaShare) * LandCelsius;
}

public interface IAirSurface
{
    Surface At(double x, double z, double hours);

    double UsualCelsius(double x, double z, double hours);
}

/// <summary>An air as it reached a place, before the storms and the rain it feeds there, blended with its neighbours: its two layers' own quantities, and the place's usual temperature.</summary>
/// <param name="SurfacePascals">The weight of its whole column.</param>
/// <param name="FootPascals">Where the lower air ends and the upper begins: the lower air's cloud base.</param>
/// <param name="Thetas">Each level's potential temperature, K, <paramref name="Vapours"/> its vapour and <paramref name="Clouds"/> its cloud water, kg/kg; under the foot, the lower air's.</param>
/// <param name="RainedKgPerSquareMetre">The water it has rained on its way.</param>
/// <param name="RainingPerSecond">How fast its rain reached the ground over the last stretch of its way, kg/m² a second: the large weather's rain where it is.</param>
/// <param name="Fog">The water the lower air's fog holds, kg/kg.</param>
public readonly record struct AirState(double Celsius, double DayKelvin, double Humidity, double Fog, double SurfacePascals, double FootPascals, double[] Thetas, double[] Vapours,
    double[] Clouds, double RainedKgPerSquareMetre, double UsualCelsius, double RainingPerSecond)
{
    public double WarmCelsius => Celsius + DayKelvin;

    /// <summary>What the wind has brought: its temperature less the place's usual one, the day's warmth apart, which the game adds itself.</summary>
    public double WarmthCelsius => Celsius - UsualCelsius;

    /// <summary>The large weather's rain where it is, mm an hour.</summary>
    public double RainMmPerHour => RainingPerSecond * SecondsPerHour;

    private const double SecondsPerHour = 3600;

    public LowerAir Lower() => new(Celsius, Humidity, DayKelvin, Fog);

    public UpperAir Upper(AirLevels levels) => new(levels, SurfacePascals, FootPascals, (double[])Thetas.Clone(), (double[])Vapours.Clone(), (double[])Clouds.Clone());

    public static AirState Of(Air air)
    {
        var (lower, upper) = (air.Lower, air.Upper);
        return new AirState(lower.Celsius, lower.DayKelvin, lower.Humidity, lower.Fog, upper.SurfacePascals, upper.FootPascals, upper.Thetas.ToArray(), upper.Vapours.ToArray(), upper.Clouds.ToArray(), 0, 0, 0);
    }

    public static AirState operator *(double weight, AirState air) =>
        new(weight * air.Celsius, weight * air.DayKelvin, weight * air.Humidity, weight * air.Fog, weight * air.SurfacePascals, weight * air.FootPascals, Scaled(weight, air.Thetas),
            Scaled(weight, air.Vapours), Scaled(weight, air.Clouds), weight * air.RainedKgPerSquareMetre, weight * air.UsualCelsius, weight * air.RainingPerSecond);

    public static AirState operator +(AirState a, AirState b) => a.Thetas is null ? b :
        new(a.Celsius + b.Celsius, a.DayKelvin + b.DayKelvin, a.Humidity + b.Humidity, a.Fog + b.Fog, a.SurfacePascals + b.SurfacePascals, a.FootPascals + b.FootPascals,
            Summed(a.Thetas, b.Thetas), Summed(a.Vapours, b.Vapours), Summed(a.Clouds, b.Clouds), a.RainedKgPerSquareMetre + b.RainedKgPerSquareMetre, a.UsualCelsius + b.UsualCelsius, a.RainingPerSecond + b.RainingPerSecond);

    private static double[] Scaled(double weight, double[] values)
    {
        var scaled = new double[values.Length];
        for (var i = 0; i < values.Length; i++) scaled[i] = weight * values[i];
        return scaled;
    }

    private static double[] Summed(double[] a, double[] b)
    {
        var summed = new double[a.Length];
        for (var i = 0; i < a.Length; i++) summed[i] = a[i] + b[i];
        return summed;
    }
}

/// <summary>
/// The air over the world. The air at a place and hour began days ago where the wind brought it from, and has lived its
/// way since: carried by the wind, meeting the sea, the ground, the sky, its own rain and the storms that feed on it.
/// Its two layers travel on their own winds, the lower air on the friction layer's and the upper air on the free wind
/// aloft, so over the last stretch of its way, <c>layersMeetHours</c>, each meets the other's own air where it stands: the lower air
/// the upper air lived there, the upper air the air under it. Before that, each lived with what it carried along, the two riding
/// the ground's wind together. The same place and hour give the same air whoever asks.
/// </summary>
/// <param name="near">What lies under the last day of an air's way, cell by cell.</param>
/// <param name="wind">The wind that carries the lower air at a place and hour, and how it rises there.</param>
/// <param name="aloft">The same for the upper air.</param>
/// <param name="far">What lies under the rest of it, over a coarser grid.</param>
public class AirMass(AirConfig config, IAirSurface near, IAirSurface far, Globe globe, int cellBlocks, Func<double, double, double, AirStep> wind,
    Func<double, double, double, AirStep> aloft, OpenSea sea, Ground ground, Sky sky, Convection storms, AirLevels levels)
{
    private const int CacheLimit = 16384;
    private const double SecondsPerHour = 3600;
    private const double NearHours = 24;

    private readonly ConcurrentDictionary<(int X, int Z, long Slot), AirState> together = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), AirState> uppers = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), AirState> lowers = new(Environment.ProcessorCount, 0);
    private readonly ConcurrentDictionary<(int X, int Z, long Slot), AirState> lived = new(Environment.ProcessorCount, 0);

    public AirState At(double x, double z, double hours) => Blended(lived, Paired, x, z, hours);

    public void Forget()
    {
        together.Clear();
        uppers.Clear();
        lowers.Clear();
        lived.Clear();
    }

    private AirState Blended(ConcurrentDictionary<(int X, int Z, long Slot), AirState> cache, Func<int, int, long, AirState> live, double x, double z, double hours)
    {
        var at = hours / config.StepHours;
        var slot = (long)Math.Floor(at);
        var later = at - slot;
        var before = Blended(cache, live, x, z, slot);
        return later == 0 ? before : (1 - later) * before + later * Blended(cache, live, x, z, slot + 1);
    }

    private AirState Blended(ConcurrentDictionary<(int X, int Z, long Slot), AirState> cache, Func<int, int, long, AirState> live, double x, double z, long slot)
    {
        var (cellX, cellZ) = (x / cellBlocks - 0.5, z / cellBlocks - 0.5);
        var (westX, northZ) = ((int)Math.Floor(cellX), (int)Math.Floor(cellZ));
        var (east, south) = (cellX - westX, cellZ - northZ);
        var blended = default(AirState);
        for (var dz = 0; dz <= 1; dz++)
        for (var dx = 0; dx <= 1; dx++)
        {
            var weight = (dx == 0 ? 1 - east : east) * (dz == 0 ? 1 - south : south);
            if (weight > 0) blended += weight * Lived(cache, live, westX + dx, northZ + dz, slot);
        }
        return blended;
    }

    private static AirState Lived(ConcurrentDictionary<(int X, int Z, long Slot), AirState> cache, Func<int, int, long, AirState> live, int cellX, int cellZ, long slot)
    {
        if (cache.TryGetValue((cellX, cellZ, slot), out var state)) return state;
        if (cache.Count > CacheLimit) cache.Clear();
        return cache.GetOrAdd((cellX, cellZ, slot), static (key, live) => live(key.X, key.Z, key.Slot), live);
    }

    private (double X, double Z, double Hours) Middle(int cellX, int cellZ, long slot) => ((cellX + 0.5) * cellBlocks, (cellZ + 0.5) * cellBlocks, slot * config.StepHours);

    private AirState Together(double x, double z, double hours) => Blended(together, Together, x, z, hours);

    private AirState UpperAt(double x, double z, double hours) => Blended(uppers, Upper, x, z, hours);

    /// <summary>The air both of whose layers rode the ground's wind together all its way: what each layer carried along.</summary>
    private AirState Together(int cellX, int cellZ, long slot)
    {
        var (x, z, hours) = Middle(cellX, cellZ, slot);
        var steps = TraceBack(wind, ref x, ref z, ref hours, config.MemoryHours, forgets: true);
        var start = far.At(x, z, hours);
        var celsius = far.UsualCelsius(x, z, hours);
        var held = (start.SeaShare + (1 - start.SeaShare) * start.Wetness) * Moisture.Saturation(start.Celsius, config.SurfacePascals);
        var humidity = Math.Min(held, Moisture.Saturation(celsius, config.SurfacePascals));
        var lower = new LowerAir(celsius, humidity);
        var share = humidity / Moisture.Saturation(celsius, config.SurfacePascals);
        var cloudBase = lower.Metres(config.SurfacePascals, double.PositiveInfinity);
        var air = new Air(lower, UpperAir.Start(levels, config.SurfacePascals, celsius, share, cloudBase > 0 ? cloudBase : config.BoundaryLayerMetres));
        var rain = new Rain(config);
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            MeetBelow(air, steps[i]);
            if (MeetAbove(air, steps[i], rain, last: i == 0)) break;
        }
        return AirState.Of(air) with { RainedKgPerSquareMetre = rain.Fallen, RainingPerSecond = rain.LastPerSecond };
    }

    /// <summary>The upper air over the last stretch of its way on the wind aloft, meeting at each stretch the air that lived under it there.</summary>
    private AirState Upper(int cellX, int cellZ, long slot)
    {
        var (x, z, hours) = Middle(cellX, cellZ, slot);
        var steps = TraceBack(aloft, ref x, ref z, ref hours, config.LayersMeetHours, forgets: false);
        var upper = Together(x, z, hours).Upper(levels);
        var rain = new Rain(config);
        var air = default(Air);
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            air = new Air(Together(steps[i].X, steps[i].Z, steps[i].Hours).Lower(), upper);
            if (MeetAbove(air, steps[i], rain, last: i == 0)) break;
        }
        return AirState.Of(air!) with { RainedKgPerSquareMetre = rain.Fallen, RainingPerSecond = rain.LastPerSecond };
    }

    /// <summary>The lower air over the last stretch of its way, meeting at each stretch the upper air that lived over it there.</summary>
    private AirState Lower(int cellX, int cellZ, long slot)
    {
        var (x, z, hours) = Middle(cellX, cellZ, slot);
        var steps = TraceBack(wind, ref x, ref z, ref hours, config.LayersMeetHours, forgets: false);
        var start = Together(x, z, hours);
        var (lower, foot) = (start.Lower(), start.FootPascals);
        var rain = new Rain(config);
        var air = default(Air);
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            air = new Air(lower, UpperAt(steps[i].X, steps[i].Z, steps[i].Hours).Upper(levels));
            air.Upper.Rest(foot, lower);
            MeetBelow(air, steps[i]);
            var last = MeetAbove(air, steps[i], rain, last: i == 0);
            foot = air.Upper.FootPascals;
            if (last) break;
        }
        return AirState.Of(air!) with { RainedKgPerSquareMetre = rain.Fallen, RainingPerSecond = rain.LastPerSecond };
    }

    /// <summary>The air at a place: its own lower air, as deep as its life left it, under its own upper air, met at its cloud base as the sea or the ground there stirs it; and the rain that reached the ground through the lower air's life, where the air under the cloud drank of it.</summary>
    private AirState Paired(int cellX, int cellZ, long slot)
    {
        var (x, z, hours) = Middle(cellX, cellZ, slot);
        var (below, above) = (Lived(lowers, Lower, cellX, cellZ, slot), Lived(uppers, Upper, cellX, cellZ, slot));
        var air = new Air(below.Lower(), above.Upper(levels));
        air.Upper.Rest(below.FootPascals, air.Lower);
        var here = new AirStep(x, z, hours, 0, 0, 0, near.At(x, z, hours), 0, 0, 0);
        sky.Meet(air, here, new Rain(config), Stirred(air, here));
        return AirState.Of(air) with { RainedKgPerSquareMetre = below.RainedKgPerSquareMetre, UsualCelsius = near.UsualCelsius(x, z, hours), RainingPerSecond = below.RainingPerSecond };
    }

    /// <summary>Whether the sea or the ground stirs the lower air from below, by its warmth or by the wind.</summary>
    private bool Stirred(Air air, in AirStep step) =>
        storms.Stirs(AirState.Of(air), step) || air.Lower.StirredByWind(step.Mps, step.Under.Celsius, air.Upper.FootMetres, air.Upper.SurfacePascals);

    /// <summary>The sea and the ground meet the lower air, mixed through its depth, up to the upper air's foot, and it comes to saturation at the ground.</summary>
    private void MeetBelow(Air air, in AirStep step)
    {
        var upper = air.Upper;
        sea.Meet(air.Lower, step, upper.FootMetres);
        ground.Meet(air.Lower, step, (upper.SurfacePascals - upper.FootPascals) / Moisture.Gravity);
        air.Lower.Settle(upper.SurfacePascals);
    }

    /// <returns>Whether this was the last stretch, which reaches the place before the storms and the rain it feeds there.</returns>
    private bool MeetAbove(Air air, in AirStep step, Rain rain, bool last)
    {
        sky.Meet(air, step, rain, Stirred(air, step));
        if (last) return true;
        storms.Meet(air, step, rain);
        return false;
    }

    /// <summary>The way that brought an air here, latest stretch first, back so many hours or, where it <paramref name="forgets"/>, to where what it carried from before no longer counts; leaves the place and hour it began at.</summary>
    private List<AirStep> TraceBack(Func<double, double, double, AirStep> carried, ref double x, ref double z, ref double hours, double backHours, bool forgets)
    {
        var length = config.StepHours;
        var blocks = globe.Blocks(length * SecondsPerHour);
        var steps = new List<AirStep>();
        var left = 1.0;
        for (var ago = 0.0; ago < backHours && (!forgets || left > config.ForgottenShare); ago += length)
        {
            var first = carried(x, z, hours);
            var (midX, midZ, midHours) = (x - first.WindX * blocks / 2, z - first.WindZ * blocks / 2, hours - length / 2);
            var under = (ago < NearHours ? near : far).At(midX, midZ, midHours);
            var step = carried(midX, midZ, midHours) with { Seconds = length * SecondsPerHour, Under = under };
            steps.Add(step);
            left *= (1 - sea.Share(step)) * (1 - ground.Share(step));
            (x, z, hours) = (x - step.WindX * blocks, z - step.WindZ * blocks, hours - length);
        }
        return steps;
    }
}
