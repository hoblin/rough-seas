using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What happens between the two layers and over them: the column stands on the pressure the field gives, the two meet at
/// the cloud base, the upper air rises or sinks, carrying its heat and its water, and both radiate to space.
/// </summary>
/// <param name="tropics">How far inside the Hadley cell a place stands. Outside it the column comes to rest on the air's own temperature, its warmth carried aloft making up for what it radiates; inside, only what rises into it warms it, and it cools until it meets the lower air's top on the lapse of the column.</param>
public class Sky(AirConfig config, Column column, Func<double, double, double> tropics)
{
    private readonly CloudBase cloudBase = new(config);

    /// <param name="stirred">Whether the sea or the ground under it stirs the lower air from below, so that it delivers.</param>
    public void Meet(Air air, in AirStep step, Rain rain, bool stirred)
    {
        var (lower, upper) = (air.Lower, air.Upper);
        var surface = step.SurfacePascals > 0 ? step.SurfacePascals : upper.SurfacePascals;
        upper.Stand(surface, lower);
        lower.Climb(step.ClimbMps * step.Seconds);
        lower.Settle(surface);
        var crossing = cloudBase.Between(lower, upper, step, stirred);
        lower.Receive(crossing, surface);
        var inTropics = tropics(step.Z, step.Hours);
        rain.Fall(air, upper.Receive(crossing, step, config.BoundaryLayerMetres, column.Tropopause(inTropics), lower), step);
        var kelvin = column.KelvinOf(config.ColumnCoolingWatts * step.Seconds, surface, lower.Celsius, inTropics);
        lower.Radiate(kelvin);
        upper.Radiate(kelvin, lower.Celsius - inTropics * column.MixedKelvin(upper.FootMetres), inTropics);
    }
}
