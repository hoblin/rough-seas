using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What happens between the two layers and over them: they meet at the cloud base, the upper air rises or sinks, the
/// column warms by the dry adiabat as it sinks and cools as it rises, less where its air is saturated, and radiates to space.
/// </summary>
/// <param name="tropics">How far inside the Hadley cell a place stands. Outside it the column comes to rest on the air's own temperature, its warmth carried aloft making up for what it radiates; inside, only what rises into it warms it.</param>
public class Sky(AirConfig config, Column column, Func<double, double, double> tropics)
{
    private readonly CloudBase cloudBase = new(config);

    public void Meet(Air air, in AirStep step, Rain rain)
    {
        var crossing = cloudBase.Between(air.Lower, air.Upper, step);
        air.Lower.Receive(crossing);
        rain.Receive(air.Upper.Receive(crossing, step, config.BoundaryLayerMetres));
        var lift = step.ConvergeMps + step.ClimbMps;
        air.Upper.MoveAbove(-lift * step.Seconds * column.SinkingWarmsKelvinPerMetre(air.Lower.WarmCelsius, config.SurfacePascals, lift > 0 ? air.Upper.SaturatedShare : 0));
        var inTropics = tropics(step.Z, step.Hours);
        var kelvin = column.KelvinOf(config.ColumnCoolingWatts * step.Seconds, config.SurfacePascals, air.Upper.AboveCelsius, inTropics);
        air.Lower.Radiate(kelvin);
        air.Upper.Radiate(kelvin, air.Lower.Celsius - inTropics * column.MixedKelvin);
    }
}
