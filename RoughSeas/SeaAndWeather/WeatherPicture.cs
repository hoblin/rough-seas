using System;
using System.IO;
using RoughSeas.Climate;
using SkiaSharp;

namespace RoughSeas.SeaAndWeather;

public abstract class WeatherLayer(string code, string unit, double low, double high) : PictureScale(code, unit, low, high)
{
    public static readonly WeatherLayer[] All = [new Pressure(), new LandHeat(), new Wind(), new Warmth(), new Rain(), new Humidity(), new Cape(), new Showers(), new Lightning()];

    /// <summary>The grid it is drawn on, in blocks; the climate map's cells unless it says otherwise.</summary>
    public virtual int? StepBlocks => null;

    /// <summary>How far round a place it is drawn unless asked otherwise.</summary>
    public virtual int RadiusBlocks => 20000;

    public abstract double Value(SeaWeatherModel model, double x, double z, double hours);

    public virtual (double X, double Z)? Arrow(SeaWeatherModel model, double x, double z, double hours) => null;

    public virtual double ArrowFullScale => 1;

    protected static SKColor ThermalRamp(double share) => Ramp(share, PictureScale.Thermal);

    private class Pressure() : WeatherLayer("pressure", "hPa at sea level, isobars every 4, the wind over it", 970, 1040)
    {
        public override double IsolineStep => 4;

        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Pascals(x, z, hours) / 100;

        public override SKColor Colour(double value) => ThermalRamp(1 - Math.Clamp((value - Low) / (High - Low), 0, 1));

        public override (double X, double Z)? Arrow(SeaWeatherModel model, double x, double z, double hours)
        {
            var wind = model.LargeWind(x, z, hours);
            return (wind.X, wind.Z);
        }

        public override double ArrowFullScale => 20;
    }

    private class LandHeat() : WeatherLayer("thermal", "hPa from the land's warmth and cold", -30, 30)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Thermal.Pascals(x, z, model.YearRel(hours)) / 100;

        public override SKColor Colour(double value) => ThermalRamp(1 - Math.Clamp((value - Low) / (High - Low), 0, 1));
    }

    private class Wind() : WeatherLayer("wind", "m/s", 0, 35)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.LargeWind(x, z, hours).Speed;

        public override (double X, double Z)? Arrow(SeaWeatherModel model, double x, double z, double hours)
        {
            var wind = model.LargeWind(x, z, hours);
            return (wind.X, wind.Z);
        }

        public override double ArrowFullScale => 20;
    }

    private class Warmth() : WeatherLayer("warmth", "°C the wind brings", -20, 20)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Air.At(x, z, hours).WarmthCelsius;

        public override SKColor Colour(double value) => ThermalRamp(Math.Clamp((value - Low) / (High - Low), 0, 1));
    }

    private class Rain() : WeatherLayer("rain", "mm/h", 0, 10)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Air.RainMmPerHour(x, z, hours);
    }

    private class Humidity() : WeatherLayer("humidity", "g/kg", 0, 25)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Air.At(x, z, hours).Humidity * 1000;
    }

    /// <summary>The food showers and thunderstorms grow on: the buoyancy the surface air would find if lifted.</summary>
    private class Cape() : WeatherLayer("cape", "J/kg the surface air finds rising", 0, 4000)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Convection.Sounding(x, z, hours).Sounding.Cape;
    }

    /// <summary>The showers' and thunderstorms' own rain, and their gust fronts' wind, on a grid fine enough to show each.</summary>
    private class Showers() : WeatherLayer("showers", "mm/h of showers and thunderstorms, their gust fronts' wind", 0, 50)
    {
        public override int? StepBlocks => 16;

        public override int RadiusBlocks => 3000;

        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Cells.At(x, z, hours).RainMmPerHour;

        public override (double X, double Z)? Arrow(SeaWeatherModel model, double x, double z, double hours)
        {
            var here = model.Cells.At(x, z, hours);
            return (here.GustX, here.GustZ);
        }

        public override double ArrowFullScale => 15;
    }

    private class Lightning() : WeatherLayer("lightning", "ground strikes a km² an hour", 0, 2)
    {
        public override int? StepBlocks => 16;

        public override int RadiusBlocks => 3000;

        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Cells.At(x, z, hours).Flashes;
    }
}

public class WeatherPicture(SeaWeatherModel model, StaticMap map)
{
    public string Draw(WeatherLayer layer, double centreX, double centreZ, int radiusBlocks, double hours, string when, string path)
    {
        return new MapPicture(map).Draw(layer, centreX, centreZ, radiusBlocks, (x, z) => layer.Value(model, x, z, hours), when, path,
            (x, z) => layer.Arrow(model, x, z, hours) ?? (0, 0), arrowFullScale: layer.ArrowFullScale, stepBlocks: layer.StepBlocks);
    }

    public static string Frame(string folder, WeatherLayer layer, int index) => Path.Combine(folder, $"{layer.Code}-{index:0000}.png");
}
