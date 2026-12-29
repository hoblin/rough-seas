using System;

namespace RoughSeas.SeaAndWeather;

/// <summary>
/// What lies over the lowest kilometre of air: drier air it draws in at its top, the faster where the winds at the ground
/// part and the air over it sinks, the drier air from aloft the free air brings down where nothing lifts it, and the cold
/// of space it radiates to. Sinking warms the column by the dry adiabat, and so
/// does rising cool it, but for the share of the air in cloud, whose own condensing keeps it as warm as the moist one.
/// </summary>
/// <param name="tropics">How far inside the Hadley cell a place stands. Outside it the column comes to rest on the air's own temperature, its warmth carried aloft making up for what it radiates; inside, only what rises into it warms it.</param>
public class Sky(AirConfig config, Column column, Func<double, double, double> tropics)
{
    public void Meet(Air air, in AirStep step)
    {
        var lift = step.ConvergeMps + step.ClimbMps;
        var seconds = step.Seconds;
        double Share(double mps) => 1 - Math.Exp(-Math.Max(0, mps) * seconds / config.BoundaryLayerMetres);
        var vapour = column.VapourOver(config.SurfacePascals, air.AboveCelsius, air.AloftKelvin, config.BoundaryLayerMetres);
        double Overhead() => vapour.JustAbove(air.HumidityAbove);
        air.MixUp((air.Humidity - Overhead()) * Share(config.EntrainmentMps));
        air.SpreadUnder(Share(-step.ConvergeMps), Overhead() * Share(-step.ConvergeMps));
        air.Gather(air.Humidity * Share(step.ConvergeMps) * (1 - AirState.Of(air).CloudShare(config)));
        air.SinkAbove(1 - Math.Exp(Math.Min(0, step.GlideMps) * seconds / vapour.DepthMetres(air.HumidityAbove)));
        air.MoveAbove(-lift * step.Seconds * column.SinkingWarmsKelvinPerMetre(air.WarmCelsius, config.SurfacePascals, lift > 0 ? AirState.Of(air).CloudShare(config) : 0));
        var inTropics = tropics(step.Z, step.Hours);
        air.Radiate(column.KelvinOf(config.ColumnCoolingWatts * step.Seconds, config.SurfacePascals, air.AboveCelsius, inTropics), inTropics * column.MixedKelvin);
    }
}
