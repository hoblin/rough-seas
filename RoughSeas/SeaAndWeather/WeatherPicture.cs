using System;
using System.IO;
using RoughSeas.Climate;
using SkiaSharp;

namespace RoughSeas.SeaAndWeather;

public abstract class WeatherLayer(string code, string unit, double low, double high) : PictureScale(code, unit, low, high)
{
    public static readonly WeatherLayer[] All = [new Pressure(), new LandHeat(), new Wind(), new Warmth(), new Rain(), new Humidity()];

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
            var wind = model.Wind(x, z, hours);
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
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Wind(x, z, hours).Speed;

        public override (double X, double Z)? Arrow(SeaWeatherModel model, double x, double z, double hours)
        {
            var wind = model.Wind(x, z, hours);
            return (wind.X, wind.Z);
        }

        public override double ArrowFullScale => 20;
    }

    private class Warmth() : WeatherLayer("warmth", "°C the wind brings", -20, 20)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.AirWarmth(x, z, hours);

        public override SKColor Colour(double value) => ThermalRamp(Math.Clamp((value - Low) / (High - Low), 0, 1));
    }

    private class Rain() : WeatherLayer("rain", "mm/h", 0, 10)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.RainMmPerHour(x, z, hours);
    }

    private class Humidity() : WeatherLayer("humidity", "g/kg", 0, 25)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Air.At(x, z, hours).Humidity * 1000;
    }
}

public class WeatherPicture(SeaWeatherModel model, StaticMap map)
{
    public string Draw(WeatherLayer layer, double centreX, double centreZ, int radiusBlocks, double hours, string when, string path)
    {
        double Middle(int cell) => (cell + 0.5) * map.CellBlocks;
        return new MapPicture(map).Draw(layer, centreX, centreZ, radiusBlocks, cell => layer.Value(model, Middle(cell.X), Middle(cell.Z), hours), when, path,
            cell => layer.Arrow(model, Middle(cell.X), Middle(cell.Z), hours) ?? (0, 0), arrowFullScale: layer.ArrowFullScale);
    }

    public static string Frame(string folder, WeatherLayer layer, int index) => Path.Combine(folder, $"{layer.Code}-{index:0000}.png");
}
