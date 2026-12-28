using System;
using System.IO;
using System.Linq;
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
        private const double TrailHours = 3;

        public override int? StepBlocks => 4;

        public override int RadiusBlocks => 1000;

        /// <summary>
        /// Each storm where it is: the ground its cells' rain crossed over the last hours as a pale swath, the edge of each living cell's rain
        /// in its kind's colour, its gust front as a white ring, a mark while it strikes, and its name and stage.
        /// </summary>
        public override void Overlay(SeaWeatherModel model, double hours, MapView view)
        {
            var reach = view.RadiusBlocks * Math.Sqrt(2);
            var trails = model.Cells.Reaching(view.CentreX - reach, view.CentreZ - reach, view.CentreX + reach, view.CentreZ + reach, hours - TrailHours, hours);
            using var swath = new SKPaint { Color = new SKColor(255, 255, 255, 40), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
            foreach (var cell in trails.Where(cell => cell.RainHours <= hours))
            {
                var (fromX, fromZ) = cell.At(cell.RainHours);
                var (toX, toZ) = cell.At(Math.Min(hours, cell.EndHours));
                swath.StrokeWidth = (float)(2 * model.Globe.Blocks(cell.RadiusMetres)) * view.PixelsPerBlock;
                view.Canvas.DrawLine(view.Pixel(fromX, fromZ), view.Pixel(toX, toZ), swath);
            }

            using var edge = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
            using var front = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.5f, PathEffect = SKPathEffect.CreateDash([6, 4], 0) };
            using var strike = new SKPaint { Color = new SKColor(255, 255, 160), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
            using var font = new SKFont(SKTypeface.Default, 12);
            using var label = new SKPaint { Color = SKColors.White, IsAntialias = true };
            foreach (var chain in model.Cells.Alive(view.CentreX, view.CentreZ, hours, reach))
            {
                var kind = model.Cells.Kind(chain);
                edge.Color = kind switch
                {
                    ConvectiveKind.Thunderstorm => new SKColor(255, 210, 0),
                    ConvectiveKind.Squall => new SKColor(255, 120, 40),
                    _ => new SKColor(120, 200, 255)
                };
                foreach (var cell in chain.Cells.Where(cell => cell.IsAlive(hours)))
                {
                    var (x, z) = cell.At(hours);
                    var middle = view.Pixel(x, z);
                    var radius = (float)model.Globe.Blocks(cell.RadiusMetres) * view.PixelsPerBlock;
                    view.Canvas.DrawCircle(middle, radius, edge);
                    if (cell.GustFrontMetres(hours) is > 0 and var gust) view.Canvas.DrawCircle(middle, (float)model.Globe.Blocks(gust) * view.PixelsPerBlock, front);
                    if (cell.Flashes(0, hours) > 0) Bolt(view.Canvas, middle, strike);

                    view.Canvas.DrawText($"{ConvectiveWords.Of(kind)}, {ConvectiveWords.Of(cell.Stage(hours))}", middle.X + radius + 3, middle.Y + 4, SKTextAlign.Left, font, label);
                }
            }
        }

        private static void Bolt(SKCanvas canvas, SKPoint at, SKPaint paint)
        {
            using var path = new SKPath();
            path.MoveTo(at.X + 3, at.Y - 9);
            path.LineTo(at.X - 3, at.Y + 1);
            path.LineTo(at.X + 3, at.Y - 1);
            path.LineTo(at.X - 3, at.Y + 9);
            canvas.DrawPath(path, paint);
        }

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
            (x, z) => layer.Arrow(model, x, z, hours) ?? (0, 0), arrowFullScale: layer.ArrowFullScale, stepBlocks: layer.StepBlocks,
            overlay: view => layer.Overlay(model, hours, view));
    }

    public static string Frame(string folder, WeatherLayer layer, int index) => Path.Combine(folder, $"{layer.Code}-{index:0000}.png");
}
