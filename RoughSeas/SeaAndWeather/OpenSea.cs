using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>The sea under the air: it gives the air its warmth and water, by the bulk transfer in the wind at 10 m.</summary>
public class OpenSea(AirConfig config, Func<double, double> surfaceRatio)
{
    /// <summary>How much lighter air grows for its vapour, as if warmer by this share of its temperature for each kg/kg.</summary>
    private const double VapourLightness = 0.61;

    /// <summary>The share of the air the sea makes its own over a stretch.</summary>
    public double Share(in AirStep step) => Share(step, config.BoundaryLayerMetres);

    private double Share(in AirStep step, double metres) => step.Under.SeaShare <= 0 ? 0 : metres <= 0 ? 1 :
        1 - Math.Exp(-step.Under.SeaShare * config.SeaTransfer * config.Gusty(surfaceRatio(step.Under.SeaShare) * step.Mps) * step.Seconds / metres);

    public void Meet(LowerAir air, in AirStep step, double metres) =>
        air.MixWith(step.Under.WaterCelsius, Moisture.Saturation(step.Under.WaterCelsius, step.SurfacePascals > 0 ? step.SurfacePascals : config.SurfacePascals), Share(step, metres));

    /// <summary>Whether air lying on it rises from it: warmer or moister at the water, and so lighter.</summary>
    public bool Stirs(in AirState air, double waterCelsius) =>
        waterCelsius - air.WarmCelsius
        + VapourLightness * (Moisture.Kelvin + air.WarmCelsius) * (Moisture.Saturation(waterCelsius, air.SurfacePascals) - air.Humidity) > 0;
}
