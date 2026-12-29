using System;
using System.Linq;

namespace RoughSeas.SeaAndWeather;

public class SeaWeatherConfig
{
    public BeaufortForce[] Beaufort = [];
    public double[] SeaBuildHours = [0];
    public double SeaSampleHours;
    public ConvectionConfig Convection = new();
    public AirConfig Air = new();
    public ThermalConfig Thermal = new();
    public LowsConfig Lows = new();
    public BeltsConfig Belts = new();
    public VanillaConfig Vanilla = new();
    public CurrentsConfig Currents = new();
    public WavesConfig Waves = new();
    public SeaMapConfig Map = new();
}

public class AirConfig
{
    public double StepHours;
    public double MemoryHours;
    public double ForgottenShare;
    public double AirDensity;
    public double RadiativeCoolingKelvinPerDay;
    public double ColumnCoolingWatts;

    /// <summary>The vapour just above the lowest kilometre over the mean of it, falling away with height as it does.</summary>
    public double VapourJustAboveOverMean => VapourOfColumnOverKilometre * BoundaryLayerMetres / VapourScaleMetres;

    /// <summary>All the vapour above the lowest kilometre over all in it, falling away so.</summary>
    public double VapourOfColumnOverKilometre => 1 / (Math.Exp(BoundaryLayerMetres / VapourScaleMetres) - 1);
    public double SurfacePascals;
    public double BoundaryLayerMetres;
    public double SeaTransfer;
    public double LandMixingKm;
    public double GustMps;
    public double EntrainmentMps;
    public double VapourScaleMetres;
    public GroundLaw Ground = new();
    public int DivergenceStepBlocks;
    public int CoarseNodeBlocks;
    public double TraceRainMmPerHour;
    public double HeavyRainMmPerHour;
    public double InPlayDays;

    /// <summary>A wind with the gusts convection stirs even in a calm.</summary>
    public double Gusty(double mps) => Math.Sqrt(mps * mps + GustMps * GustMps);

    /// <summary>
    /// Rain on vanilla's scale for <c>WeatherSystemBase.GetRainCloudness</c>: clouds gather from 0 and rain falls above 0.5,
    /// its rainfall the excess, heaviest at heavy rain.
    /// </summary>
    public double Cloudness(double rainMmPerHour) =>
        rainMmPerHour >= TraceRainMmPerHour ? 0.5 + Math.Min(1, rainMmPerHour / HeavyRainMmPerHour) : 0.5 * rainMmPerHour / TraceRainMmPerHour;
}

public class LowsConfig
{
    public double CellKm;
    public double SlotHours;
    public double SeedsPerMillionKm2PerDay;
    public ValueRange WavelengthKm = new();
    public ValueRange TightRadiusKm = new();
    public ValueRange SeedPascals = new();
    public double StepHours;
    public double LongestLifeHours;
    public double FillsBelowPascals;
    public double SaturatedRoom;
    public double LetGoHours;
    public HollandProfile Holland = new();
    public double BuoyancyFrequency;
    public double TropopauseMetres;
    public double GradientSpanKm;
    public int NodeBlocks;
    public double SeaDrag;
    public double LandDrag;
    public WarmCoreLaw WarmCore = new();
    public double SeaShareForWarmCore;
    public double GenesisLatitudeDegrees;
    public double GenesisCelsius;
    public PotentialIntensity PotentialIntensity = new();
    public double BetaDriftMps;
    public double FastestMps;
    public SurfaceWind Surface = new();
    public double LowShare;
    public StormName[] Names = [];
    public double WeatherEventPresence;

    public StormName? NameOf(double peakMps) => Names.LastOrDefault(name => peakMps >= name.MinMps);

    public int RankOf(string? code) => Array.FindIndex(Names, name => name.Code == code) + 1;

    public string? CodeOf(double rank)
    {
        var index = (int)Math.Round(rank) - 1;
        return index >= 0 && index < Names.Length ? Names[index].Code : null;
    }
}

public class PotentialIntensity
{
    public double BaseMps;
    public double RiseMps;
    public double PerCelsius;
    public double ReferenceCelsius;
    public double WarmestCelsius;

    public double At(double seaCelsius) => BaseMps + RiseMps * Math.Exp(PerCelsius * (Math.Min(seaCelsius, WarmestCelsius) - ReferenceCelsius));
}

public class WarmCoreLaw
{
    public double DragCoefficient;
    public double BoundaryLayerMetres;
    public double Efficiency;
    public double Kappa;
    public double Ventilation;
    public double SeedMoisture;
    public double SubstepSeconds;
    public double EyewallRatio;
    public double ShearSpanMetres;

    public double Rate => DragCoefficient / (2 * BoundaryLayerMetres);

    public double Beta => 1 - Efficiency - Kappa;

    public double Gamma => Efficiency + Kappa;
}

public class HollandProfile
{
    public double EnvironmentHPa;
    public double TwoAtHPa;
    public double HPaPerUnit;
    public double LeastB;
    public double MostB;

    /// <summary>The core's pressure fall and Holland's B for its gradient wind: V² = B Δp / (ρ e), B rising with the fall as Harper and Holland's fit has it.</summary>
    public (double Pascals, double B) Of(double gradientMps, double airDensity)
    {
        if (gradientMps <= 0) return (0, LeastB);
        var held = airDensity * Math.E * gradientMps * gradientMps / 100;
        var atNoFall = 2 - (EnvironmentHPa - TwoAtHPa) / HPaPerUnit;
        var fall = HPaPerUnit / 2 * (-atNoFall + Math.Sqrt(atNoFall * atNoFall + 4 * held / HPaPerUnit));
        var b = Math.Clamp(atNoFall + fall / HPaPerUnit, LeastB, MostB);
        return (held / b * 100, b);
    }
}

public class SurfaceWind
{
    public double SeaRatio;
    public double LandRatio;

    public double Ratio(double seaShare) => seaShare * SeaRatio + (1 - seaShare) * LandRatio;

}

public class StormName
{
    public string Code = "";
    public double MinMps;
    public string? WeatherEvent;
}

public class BeltsConfig
{
    public int SamplesAlongLatitude;
    public double RowSearchBlocks;
    public double HadleyDepthMetres;
    public double TropopauseMetres;
    public double SurfaceShareOfUpperWind;
    public double WeakGradientEdgeDegrees;
    public double SteeringMetres;
}

public class ThermalConfig
{
    public int NodeBlocks;
    public double SmoothingKm;
    public double DepthMetres;
    public double SurfacePascals;
}

public class WavesConfig
{
    public double RealPolarEquatorMetres;
    public double KneeMetres;
    public double CeilingMetres;
    public int FetchStepBlocks;
    public int OpenSeaStepBlocks;
    public int MaxFetchBlocks;
    public int FetchDirections;
    public double FetchCacheHours;
    public double OpenSeaDepthMetres;
    public int SoundingBlocks;
}

public class SeaMapConfig
{
    public int CellBlocks;
    public double UpdateSeconds;
    public double StaleSeconds;
    public int Builders;
}

public class CurrentsConfig
{
    public double GyreDegrees;
    public double BoundaryFraction;
    public double WesternBoundaryMps;
    public double InteriorMps;
    public double WesternBoundaryCelsius;
    public double EasternBoundaryCelsius;
    public int BasinReachBlocks;
}

public class BeaufortForce
{
    public int Force;
    public string Name = "";
    public double MinMps;
}

public class VanillaConfig
{
    public double UnitsPerMps;
    public double RegionRefreshHours;
    public double WindLeaseHours;
    public double WindResendStrength;
    public double CloudSpeedPerMps;
    public double StormCloudBrightness;
}

public class ValueRange
{
    public double Min;
    public double Max;

    public double Lerp(double t) => Min + (Max - Min) * t;
}

