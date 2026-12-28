using System;
using System.Collections.Generic;

namespace RoughSeas.SeaAndWeather;

/// <summary>One low's or high's whole life, stepped from its seed by what it meets: growth on the contrast, its warm core, the ground's drag and its drift.</summary>
public class LowLife(LowsConfig config, Globe globe, ISurroundings around, Func<double, double, double, (double X, double Z)> steering,
    Func<double, double, double, double> ascent, Func<double, double, double, double> shear, SystemWind wind, double airDensity)
{
    private const double Gravity = 9.81;
    private const double Kelvin = 273.15;
    private const double SecondsPerHour = 3600;
    private const double FadedMps = 1;

    public static double BroadMetres(double wavelengthMetres) => wavelengthMetres / (4 * Math.PI);

    public T Seed<T>((int X, int Z, long Slot) key, double bornHours, double wavelengthMetres, double tightMetres) where T : PressureSystem, new() => new()
    {
        Key = key, BornHours = bornHours, StepHours = config.StepHours, BroadMetres = BroadMetres(wavelengthMetres), TightMetres = tightMetres, Holland = config.Holland
    };

    public T Live<T>(T proto, double x, double z, double wavelengthMetres, double depth) where T : PressureSystem
    {
        var broadMetres = proto.BroadMetres;
        var steps = (int)Math.Ceiling(config.LongestLifeHours / config.StepHours);
        var seconds = config.StepHours * SecondsPerHour;
        var track = new List<LowState> { new(x, z, depth, 0, 0) };
        var (broad, tightMps, moisture, hours, matured) = (depth, 0.0, 0.0, proto.BornHours, false);
        for (var step = 0; step < steps && broad + proto.TightPascals(tightMps, airDensity) >= config.FillsBelowPascals; step++)
        {
            var here = around.At(x, z, hours);
            var coriolis = Math.Abs(globe.Coriolis(z));
            var kelvin = Kelvin + here.Celsius;
            var ratio = config.Surface.Ratio(here.SeaShare);
            var drag = (here.SeaShare * config.SeaDrag + (1 - here.SeaShare) * config.LandDrag) * ratio * ratio / config.TropopauseMetres;
            var state = new LowState(x, z, broad, tightMps, 0);
            var shape = proto.Shape(state, airDensity);
            var broadWind = shape with { TightPascals = 0 };
            var broadMps = broadWind.GradientWind(broadMetres, coriolis, airDensity);

            var growth = Eady.GrowthPerSecond(here.GradientCelsiusPerMetre, kelvin, coriolis, wavelengthMetres, config.BuoyancyFrequency, config.TropopauseMetres);
            var saturated = coriolis > 0 ? Gravity * here.GradientCelsiusPerMetre * config.TropopauseMetres / (coriolis * kelvin) : 0;
            var geostrophic = coriolis > 0 ? broad / broadMetres / (airDensity * coriolis) : double.PositiveInfinity;
            var contrastRoom = saturated > 0 ? Math.Max(0, 1 - geostrophic * geostrophic / (8 * Math.PI * saturated * saturated / 3)) : 0;
            var room = proto.Room(contrastRoom, broad, coriolis, airDensity);
            matured |= room <= config.SaturatedRoom;
            broad *= Math.Exp(((matured ? -growth : growth * room) - drag * broadMps) * seconds);
            if (proto.HoldsAWarmCore) (tightMps, moisture) = WarmCore(tightMps, moisture, here, x, z, hours, seconds);

            var (driftX, driftZ) = Drift(x, z, hours, proto.Sense);
            x += globe.Blocks(driftX * seconds);
            z += globe.Blocks(driftZ * seconds);
            hours += config.StepHours;
            var next = new LowState(x, z, broad, tightMps, 0);
            track.Add(next with { PeakMps = wind.PeakMps(proto, next, Math.Abs(globe.Coriolis(z)), around.At(x, z, hours).SeaShare) });
        }
        var lettingGo = (int)Math.Ceiling(config.LetGoHours / config.StepHours);
        if (track.Count > steps)
        {
            for (var step = 0; step < lettingGo && step < track.Count; step++)
            {
                var index = track.Count - 1 - step;
                var share = (double)step / lettingGo;
                var faded = track[index] with { BroadPascals = track[index].BroadPascals * share, TightMps = track[index].TightMps * share };
                track[index] = faded with { PeakMps = wind.PeakMps(proto, faded, Math.Abs(globe.Coriolis(faded.Z)), around.At(faded.X, faded.Z, proto.BornHours + index * config.StepHours).SeaShare) };
            }
        }
        return proto with { Track = [.. track] };
    }

    private (double Mps, double Moisture) WarmCore(double gradientMps, double moisture, Around here, double x, double z, double hours, double seconds)
    {
        var law = config.WarmCore;
        var overSea = here.SeaShare >= config.SeaShareForWarmCore;
        if (gradientMps <= 0)
        {
            var forming = overSea && here.SeaCelsius >= config.GenesisCelsius && Math.Abs(globe.Degrees(z)) >= config.GenesisLatitudeDegrees && ascent(x, z, hours) > 0;
            if (!forming) return (0, 0);
            moisture = law.SeedMoisture;
        }
        var potential = overSea ? config.PotentialIntensity.At(here.SeaCelsius) : 0;
        var sheared = shear(x, z, hours);
        var mps = gradientMps * law.EyewallRatio;
        for (var done = 0.0; done < seconds; done += law.SubstepSeconds)
        {
            var dt = Math.Min(law.SubstepSeconds, seconds - done);
            var cubed = moisture * moisture * moisture;
            var gain = law.Rate * (law.Beta * potential * potential * cubed - (1 - law.Gamma * cubed) * mps * mps);
            var moistening = law.Rate * ((1 - moisture) * mps - law.Ventilation * sheared * moisture);
            mps = Math.Max(0, mps + gain * dt);
            moisture = Math.Clamp(moisture + moistening * dt, 0, 1);
        }
        return mps < FadedMps ? (0, 0) : (mps / law.EyewallRatio, moisture);
    }

    private (double X, double Z) Drift(double x, double z, double hours, double sense)
    {
        var (steerX, steerZ) = steering(x, z, hours);
        var north = globe.NorthZ(z);
        var poleward = (globe.Northern(z) ? 1 : -1) * north;
        var west = north;
        var (betaX, betaZ) = (config.BetaDriftMps * Math.Sqrt(0.5) * west, config.BetaDriftMps * Math.Sqrt(0.5) * poleward * sense);
        var (driftX, driftZ) = (steerX + betaX, steerZ + betaZ);
        var speed = Math.Sqrt(driftX * driftX + driftZ * driftZ);
        return speed > config.FastestMps ? (driftX * config.FastestMps / speed, driftZ * config.FastestMps / speed) : (driftX, driftZ);
    }
}
