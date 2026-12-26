using System;

namespace RoughSeas.SeaAndWeather;

public class SeaWeatherConfig
{
    public BeaufortForce[] Beaufort = [];
    public double[] SeaBuildHours = [0];
    public double SeaSampleHours;
    public PrevailingWind[] PrevailingWinds = [];
    public BackgroundWindConfig Background = new();
    public ShowersConfig Showers = new();
    public AirConfig Air = new();
    public ThermalConfig Thermal = new();
    public LowsConfig Lows = new();
    public StormTypeConfig[] Storms = [];
    public StormShapeConfig Storm = new();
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
    public double SurfacePascals;
    public double BoundaryLayerMetres;
    public double SeaTransfer;
    public double LandMixingKm;
    public double GustMps;
    public int DivergenceStepBlocks;
    public double TraceRainMmPerHour;
    public double HeavyRainMmPerHour;
    public double InPlayDays;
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
    public double Peakedness;
    public double BuoyancyFrequency;
    public double TropopauseMetres;
    public double GradientSpanKm;
    public int NodeBlocks;
    public double SeaDrag;
    public double LandDrag;
    public double EnthalpyTransfer;
    public double WarmCoreMetres;
    public double GenesisCelsius;
    public PotentialIntensity PotentialIntensity = new();
    public double BetaDriftMps;
    public double FastestMps;
    public SurfaceWind Surface = new();
    public StormName[] Names = [];
}

public class PotentialIntensity
{
    public double BaseMps;
    public double RiseMps;
    public double PerCelsius;
    public double ReferenceCelsius;

    public double At(double seaCelsius) => BaseMps + RiseMps * Math.Exp(PerCelsius * (seaCelsius - ReferenceCelsius));
}

public class SurfaceWind
{
    public double SeaRatio;
    public double SeaInflowDegrees;
    public double LandRatio;
    public double LandInflowDegrees;
}

public class StormName
{
    public string Code = "";
    public double MinMps;
    public string? WeatherEvent;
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
    public double TickBudgetMilliseconds;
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

public class PrevailingWind
{
    public double MaxLatitude;
    public double NorthFromDegrees;
    public double SouthFromDegrees;
}

public class BackgroundWindConfig
{
    public double LandMeanMps;
    public double SeaMeanMps;
    public double SeaRampBlocks;
    public double SpreadFraction;
    public double SpatialScale;
    public double TimeScaleHours;
    public double VeerDegrees;
}

public class ShowersConfig
{
    public double SpatialScale;
    public double TimeScaleHours;
    public double[][] RainShares = [];
    public double Span;
    public double WettestRain;

    public double ShareAt(double rainfall) => Curve.At(RainShares, rainfall);
}

public class StormTypeConfig
{
    public string Code = "";
    public double CellKm;
    public double SlotHours;
    public double BirthsPerMillionKm2PerDay;
    public Window? Latitude;
    public Window? Temperature;
    public double RainfallExponent;
    public double[] MonthlyWeight = [];
    public ValueRange RadiusKm = new();
    public Spread PeakMps = new();
    public GradientStrength? StrengthByGradient;
    public ValueRange LifetimeHours = new();
    public ValueRange SpeedKmPerHour = new();
    public bool Cyclonic;
    public double EyeFraction;
    public double RimFraction;
    public double Rain;
    public double OverLand;
    public string? WeatherEvent;
}

public class StormShapeConfig
{
    public double GradientSpanKm;
    public double RiseFraction;
    public double FallFraction;
    public double TrackSpreadDegrees;
    public double InflowDegrees;
    public double WeatherEventThreshold;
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

public class GradientStrength
{
    public double ReferenceCelsiusPer1000Km;
    public double Exponent;
}

public class Spread
{
    public double Mean;
    public double Deviation;
    public double Min;
    public double Max;

    public double Draw(double first, double second) =>
        Math.Clamp(Mean + Deviation * Math.Sqrt(-2 * Math.Log(1 - first)) * Math.Cos(2 * Math.PI * second), Min, Max);
}

public class Window
{
    public double Min;
    public double Optimum;
    public double Max;

    public double Weight(double value)
    {
        if (value <= Min || value >= Max) return 0;
        return value < Optimum
            ? (value - Min) / (Optimum - Min)
            : (Max - value) / (Max - Optimum);
    }
}
