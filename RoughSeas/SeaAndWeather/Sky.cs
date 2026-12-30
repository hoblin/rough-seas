using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What happens between the two layers and over them: they meet at the cloud base, the upper air rises or sinks, the
/// column warms by the dry adiabat as it sinks and cools as it rises, the heat of the water it condenses warms it, and it
/// radiates to space.
/// </summary>
/// <param name="tropics">How far inside the Hadley cell a place stands. Outside it the column comes to rest on the air's own temperature, its warmth carried aloft making up for what it radiates; inside, only what rises into it warms it.</param>
public class Sky(AirConfig config, Column column, Func<double, double, double> tropics)
{
    private readonly CloudBase cloudBase = new(config);

    public void Meet(Air air, in AirStep step, Rain rain)
    {
        var crossing = cloudBase.Between(air.Lower, air.Upper, step);
        air.Lower.Receive(crossing);
        var condensed = air.Upper.Receive(crossing, step, config.BoundaryLayerMetres);
        rain.Receive(condensed);
        var inTropics = tropics(step.Z, step.Hours);
        air.Upper.MoveAbove(-(step.ConvergeMps + step.ClimbMps) * step.Seconds * column.SinkingWarmsKelvinPerMetre);
        air.Upper.WarmAbove(column.KelvinOf(Moisture.LatentHeat * condensed, config.SurfacePascals, air.Upper.AboveCelsius, inTropics), footShortKelvin: 0);
        var kelvin = column.KelvinOf(config.ColumnCoolingWatts * step.Seconds, config.SurfacePascals, air.Upper.AboveCelsius, inTropics);
        air.Lower.Radiate(kelvin);
        air.Upper.Radiate(kelvin, air.Lower.Celsius - inTropics * column.MixedKelvin);
    }
}
