using System;
using System.IO;
using System.Linq;
using RoughSeas.Climate;
using SkiaSharp;

namespace RoughSeas.SeaAndWeather;

public abstract class WeatherLayer(string code, string unit, double low, double high) : PictureScale(code, unit, low, high)
{
    public static readonly WeatherLayer[] All = [new Pressure(), new LandHeat(), new Wind(), new Warmth(), new Rain(), new Humidity(), new Cape(), new Showers(), new Lightning(), new Cloudiness(), new Sky()];

    /// <summary>The grid it is drawn on, in blocks; the climate map's cells unless it says otherwise.</summary>
    public virtual int? StepBlocks => null;

    /// <summary>How far round a place it is drawn unless asked otherwise.</summary>
    public virtual int RadiusBlocks => 20000;

    public abstract double Value(SeaWeatherModel model, double x, double z, double hours);

    public virtual (double X, double Z)? Arrow(SeaWeatherModel model, double x, double z, double hours) => null;

    public virtual double ArrowFullScale => 1;

    /// <summary>What it draws over its grid: the things the weather is made of, where they are.</summary>
    public virtual void Overlay(SeaWeatherModel model, double hours, MapView view)
    {
    }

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

    private class Wind() : WeatherLayer("wind", "m/s of the large weather", 0, 35)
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

    private class Rain() : WeatherLayer("rain", "mm/h of the large weather", 0, 10)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.LargeRainMmPerHour(x, z, hours);
    }

    private class Humidity() : WeatherLayer("humidity", "g/kg", 0, 25)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Air.At(x, z, hours).Humidity * 1000;
    }

    /// <summary>The food showers and thunderstorms grow on: the buoyancy the surface air would find if lifted.</summary>
    private class Cape() : WeatherLayer("cape", "J/kg the surface air finds rising", 0, 4000)
    {
        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.Convection.Sounding(x, z, hours).Cape;
    }

    /// <summary>The showers' and thunderstorms' own rain, close enough to show each, in a picture the size of the large weather's.</summary>
    private class Showers() : WeatherLayer("showers", "mm/h of showers and thunderstorms", 0, 50)
    {
        private const double TrailHours = 3;

        public override int? StepBlocks => 25;

        /// <summary>By the root of the rain, so light rain shows beside a downpour.</summary>
        public override SKColor Colour(double value) => Ramp(Math.Sqrt(Math.Clamp((value - Low) / (High - Low), 0, 1)), Cool);

        public override int RadiusBlocks => 1000;

        /// <summary>
        /// Each storm where it is: the ground its cells' rain crossed over the last hours as a pale swath, the edge of each downpour
        /// and of its light rain in its kind's colour, and a bolt while it strikes.
        /// </summary>
        public override void Overlay(SeaWeatherModel model, double hours, MapView view) => Storms(model, hours, view);

        public static void Storms(SeaWeatherModel model, double hours, MapView view)
        {
            var reach = view.RadiusBlocks * Math.Sqrt(2);
            var storms = model.SmallStorms.Reaching(view.CentreX - reach, view.CentreZ - reach, view.CentreX + reach, view.CentreZ + reach, hours - TrailHours, hours);
            using var swath = new SKPaint { Color = new SKColor(255, 255, 255, 40), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
            foreach (var cell in storms.SelectMany(storm => storm.Downpours).Where(cell => cell.RainHours <= hours))
            {
                var (fromX, fromZ) = cell.At(cell.RainHours);
                var (toX, toZ) = cell.At(Math.Min(hours, cell.EndHours));
                swath.StrokeWidth = (float)(2 * model.Globe.Blocks(cell.RadiusMetres)) * view.PixelsPerBlock;
                view.Canvas.DrawLine(view.Pixel(fromX, fromZ), view.Pixel(toX, toZ), swath);
            }

            using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f };
            using var strike = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f };
            foreach (var storm in storms)
            {
                edge.Color = storm.Kind switch
                {
                    ConvectiveKind.Thunderstorm => new SKColor(255, 210, 0),
                    ConvectiveKind.Squall => new SKColor(255, 120, 40),
                    _ => new SKColor(120, 200, 255)
                };
                if (storm.Light is { } light && light.Falls(hours)) Ring(view, light.At(hours), model.Globe.Blocks(light.RadiusMetres(hours)), edge);
                foreach (var cell in storm.Downpours.Where(cell => cell.Falling(hours) > 0))
                {
                    var radius = model.Globe.Blocks(cell.RadiusMetres);
                    Ring(view, cell.At(hours), radius, edge);
                    if (cell.StrikesAt(0, hours) <= 0) continue;
                    var (x, z) = cell.At(hours);
                    Bolt(view.Canvas, view.Pixel(x + radius, z - radius), strike);
                }
            }
        }

        private static void Ring(MapView view, (double X, double Z) middle, double radiusBlocks, SKPaint paint) =>
            view.Canvas.DrawCircle(view.Pixel(middle.X, middle.Z), (float)radiusBlocks * view.PixelsPerBlock, paint);

        private static void Bolt(SKCanvas canvas, SKPoint at, SKPaint paint)
        {
            using var path = new SKPath();
            path.MoveTo(at.X + 2, at.Y - 5);
            path.LineTo(at.X - 2, at.Y + 0.5f);
            path.LineTo(at.X + 2, at.Y - 0.5f);
            path.LineTo(at.X - 2, at.Y + 5);
            canvas.DrawPath(path, paint);
        }

        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.SmallStorms.At(x, z, hours).RainMmPerHour;
    }

    /// <summary>The large weather's cloud under the rain that falls, the large weather's and the storms', and the storms themselves, as the showers' film draws them.</summary>
    private class Sky() : Cloudiness("sky", "share of daylight the large weather's cloud keeps from the ground, under rain by its strength and the storms' edges")
    {
        private const double TraceMmPerHour = 0.1;
        private const double HeavyMmPerHour = 20;

        public override void Overlay(SeaWeatherModel model, double hours, MapView view)
        {
            var step = StepBlocks ?? 25;
            var size = (float)step * view.PixelsPerBlock;
            using var paint = new SKPaint();
            for (var z = view.CentreZ - view.RadiusBlocks; z < view.CentreZ + view.RadiusBlocks; z += step)
            for (var x = view.CentreX - view.RadiusBlocks; x < view.CentreX + view.RadiusBlocks; x += step)
            {
                var rain = model.RainMmPerHour(x + step / 2.0, z + step / 2.0, hours);
                if (rain < TraceMmPerHour) continue;
                paint.Color = new SKColor(40, 200, 120, (byte)(60 + 160 * Math.Sqrt(Math.Min(1, rain / HeavyMmPerHour))));
                var corner = view.Pixel(x, z);
                view.Canvas.DrawRect(corner.X, corner.Y, size, size, paint);
            }
            Showers.Storms(model, hours, view);
        }
    }

    /// <summary>The large weather's cloud and its field of cumulus, as the share of the daylight it keeps from the ground: clear sky white, the thicker the cloud the darker; the showers' and thunderstorms' own clouds are not in it.</summary>
    private class Cloudiness(string code = "clouds", string unit = "share of daylight the large weather's cloud keeps from the ground") : WeatherLayer(code, unit, 0, 1)
    {
        private const double Clear = 0.01;
        private static readonly SKColor[] Darkening = [new(235, 235, 235), new(150, 170, 200), new(70, 90, 140), new(25, 20, 60)];

        public override int? StepBlocks => 25;

        public override int RadiusBlocks => 1000;

        public override SKColor Colour(double value) => value < Clear ? SKColors.White : Ramp(Math.Clamp(value, 0, 1), Darkening);

        public override double Value(SeaWeatherModel model, double x, double z, double hours) => 1 - model.CloudsAt(x, z, hours).Transmits(model.CloudOptics);
    }

    private class Lightning() : WeatherLayer("lightning", "ground strikes a km² an hour", 0, 2)
    {
        public override int? StepBlocks => 16;

        public override int RadiusBlocks => 3000;

        public override double Value(SeaWeatherModel model, double x, double z, double hours) => model.SmallStorms.At(x, z, hours).Strikes;
    }
}

public class WeatherPicture(SeaWeatherModel model, StaticMap map)
{
    public string Draw(WeatherLayer layer, double centreX, double centreZ, int radiusBlocks, double hours, string when, string path)
    {
        return new MapPicture(map).Draw(layer, centreX, centreZ, radiusBlocks, (x, z) => layer.Value(model, x, z, hours), when, path,
            (x, z) => layer.Arrow(model, x, z, hours) ?? (0, 0), arrowFullScale: layer.ArrowFullScale, stepBlocks: layer.StepBlocks,
            overlay: view => layer.Overlay(model, hours, view));
    }

    public static string Frame(string folder, WeatherLayer layer, int index) => Path.Combine(folder, $"{layer.Code}-{index:0000}.png");
}
