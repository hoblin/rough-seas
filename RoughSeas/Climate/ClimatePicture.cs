using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SkiaSharp;

namespace RoughSeas.Climate;

public abstract class PictureScale(string code, string unit, double low, double high)
{
    protected static readonly SKColor[] Cool = [new(68, 1, 84), new(59, 82, 139), new(33, 145, 140), new(94, 201, 98), new(253, 231, 37)];
    protected static readonly SKColor[] Thermal = [new(49, 54, 149), new(116, 173, 209), new(255, 255, 191), new(244, 109, 67), new(165, 0, 38)];

    public string Code => code;
    public string Unit => unit;
    public double Low => low;
    public double High => high;

    public virtual SKColor Colour(double value) => Ramp(Math.Clamp((value - low) / (high - low), 0, 1), Cool);

    public virtual double IsolineStep => 0;

    protected static SKColor Ramp(double share, SKColor[] stops)
    {
        var at = share * (stops.Length - 1);
        var index = Math.Min((int)at, stops.Length - 2);
        var (from, to, t) = (stops[index], stops[index + 1], at - index);
        return new SKColor((byte)(from.Red + (to.Red - from.Red) * t), (byte)(from.Green + (to.Green - from.Green) * t), (byte)(from.Blue + (to.Blue - from.Blue) * t));
    }
}

public abstract class PictureLayer(string code, string unit, double low, double high) : PictureScale(code, unit, low, high)
{
    public static readonly PictureLayer[] All = [new UsualTemperature(), new SeasonalSwing(), new SeaShareLayer(), new GroundWetness(), new LandHeight()];

    public abstract double Value(ClimateMap map, ClimateCell cell, double yearRel);
}

public class UsualTemperature() : PictureLayer("temperature", "°C", -50, 40)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => map.UsualCelsius(cell, yearRel);

    public override SKColor Colour(double value) => Ramp(Math.Clamp((value - Low) / (High - Low), 0, 1), Thermal);
}

public class SeasonalSwing() : PictureLayer("season", "°C from the yearly mean", -25, 25)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => map.SwingCelsius(cell, yearRel);

    public override SKColor Colour(double value) => Ramp(Math.Clamp((value - Low) / (High - Low), 0, 1), Thermal);
}

public class SeaShareLayer() : PictureLayer("sea", "share of sea", 0, 1)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => cell.SeaShare;
}

public class GroundWetness() : PictureLayer("wetness", "worldgen rainfall", 0, 1)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => cell.Wetness;
}

public class LandHeight() : PictureLayer("height", "blocks above the sea", 0, 120)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => cell.GroundBlocks;
}

public class ClimatePicture(ClimateMap map)
{
    public string Draw(PictureLayer layer, double centreX, double centreZ, int radiusBlocks, double yearRel, string when, string folder, string name) =>
        new MapPicture(map.Static).Draw(layer, centreX, centreZ, radiusBlocks, (x, z) => layer.Value(map, map.Static.CellAt(x, z), yearRel), when, Path.Combine(folder, name));
}

/// <summary>A picture being drawn, for what a layer draws over its grid: where a place in blocks falls on it.</summary>
public sealed record MapView(SKCanvas Canvas, Func<double, double, SKPoint> Pixel, float PixelsPerBlock, double CentreX, double CentreZ, double RadiusBlocks);

public class MapPicture(StaticMap map)
{
    private const int PixelsPerCell = 4;
    private const int RampPixels = 16;
    private const int LinePixels = 18;
    private const int LegendPixels = RampPixels + 2 * LinePixels;
    private const double CoastShare = 0.5;

    /// <summary>Draws a quantity round a place, a pixel square a step of the grid: the climate map's cells unless a finer step is given.</summary>
    public string Draw(PictureScale scale, double centreX, double centreZ, int radiusBlocks, Func<double, double, double> value, string when, string path,
        Func<double, double, (double X, double Z)>? arrow = null, int arrowEveryCells = 8, double arrowFullScale = 1, int? stepBlocks = null,
        Action<MapView>? overlay = null)
    {
        var step = stepBlocks ?? map.CellBlocks;
        var (centreCellX, centreCellZ) = ((int)Math.Floor(centreX / step), (int)Math.Floor(centreZ / step));
        var radius = radiusBlocks / step;
        var side = 2 * radius + 1;
        var middles = new (double X, double Z)[side * side];
        for (var z = 0; z < side; z++)
        for (var x = 0; x < side; x++)
        {
            middles[z * side + x] = ((centreCellX - radius + x + 0.5) * step, (centreCellZ - radius + z + 0.5) * step);
        }
        var values = middles.AsParallel().AsOrdered().Select(at => value(at.X, at.Z)).ToArray();
        var seaShares = middles.Select(at => step >= map.CellBlocks ? map.CellAt(at.X, at.Z).SeaShare : map.SeaShareAt(at.X, at.Z)).ToArray();

        using var bitmap = new SKBitmap(side * PixelsPerCell, side * PixelsPerCell + LegendPixels);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var paint = new SKPaint();
        for (var i = 0; i < middles.Length; i++)
        {
            paint.Color = Coast(seaShares, side, i) ? SKColors.Black : scale.Colour(values[i]);
            canvas.DrawRect(i % side * PixelsPerCell, i / side * PixelsPerCell, PixelsPerCell, PixelsPerCell, paint);
        }
        if (scale.IsolineStep > 0) Isolines(canvas, values, side, scale.IsolineStep);
        if (arrow != null) Arrows(canvas, middles, side, arrow, arrowEveryCells, arrowFullScale);
        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, side * PixelsPerCell, side * PixelsPerCell));
        overlay?.Invoke(new MapView(canvas,
            (x, z) => new SKPoint((float)((x / step - (centreCellX - radius)) * PixelsPerCell), (float)((z / step - (centreCellZ - radius)) * PixelsPerCell)),
            (float)PixelsPerCell / step, centreX, centreZ, radiusBlocks));
        canvas.Restore();
        paint.Color = SKColors.White;
        canvas.DrawRect(radius * PixelsPerCell + 1, radius * PixelsPerCell + 1, PixelsPerCell - 2, PixelsPerCell - 2, paint);
        ScaleBar(canvas, side * PixelsPerCell, side * step);
        Legend(canvas, scale, side * PixelsPerCell, side * PixelsPerCell, values, when);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = File.Create(path);
        bitmap.Encode(file, SKEncodedImageFormat.Png, 100);
        return path;
    }

    private static void Arrows(SKCanvas canvas, (double X, double Z)[] middles, int side, Func<double, double, (double X, double Z)> arrow, int every, double fullScale)
    {
        using var line = new SKPaint { Color = SKColors.White, StrokeWidth = 1.5f, IsAntialias = true, Style = SKPaintStyle.Stroke };
        var longest = every * PixelsPerCell * 0.9;
        for (var z = every / 2; z < side; z += every)
        for (var x = every / 2; x < side; x += every)
        {
            var (vx, vz) = arrow(middles[z * side + x].X, middles[z * side + x].Z);
            var length = Math.Sqrt(vx * vx + vz * vz);
            if (length <= 0) continue;
            var scale = longest * Math.Min(1, length / fullScale) / length;
            var (fromX, fromZ) = ((x + 0.5f) * PixelsPerCell, (z + 0.5f) * PixelsPerCell);
            var (toX, toZ) = ((float)(fromX + vx * scale), (float)(fromZ + vz * scale));
            canvas.DrawLine(fromX, fromZ, toX, toZ, line);
            var (headX, headZ) = (vx / length, vz / length);
            const float head = 4;
            canvas.DrawLine(toX, toZ, (float)(toX - head * (headX + 0.5 * headZ)), (float)(toZ - head * (headZ - 0.5 * headX)), line);
            canvas.DrawLine(toX, toZ, (float)(toX - head * (headX - 0.5 * headZ)), (float)(toZ - head * (headZ + 0.5 * headX)), line);
        }
    }

    private static void Isolines(SKCanvas canvas, double[] values, int side, double step)
    {
        using var paint = new SKPaint { Color = new SKColor(40, 40, 40) };
        for (var i = 0; i < values.Length; i++)
        {
            var (x, z) = (i % side, i / side);
            var band = Math.Floor(values[i] / step);
            if (x + 1 < side && Math.Floor(values[i + 1] / step) != band) canvas.DrawRect((x + 1) * PixelsPerCell - 1, z * PixelsPerCell, 1, PixelsPerCell, paint);
            if (z + 1 < side && Math.Floor(values[i + side] / step) != band) canvas.DrawRect(x * PixelsPerCell, (z + 1) * PixelsPerCell - 1, PixelsPerCell, 1, paint);
        }
    }

    private static bool Coast(double[] seaShares, int side, int i)
    {
        var sea = seaShares[i] >= CoastShare;
        var (x, z) = (i % side, i / side);
        return (x + 1 < side && seaShares[i + 1] >= CoastShare != sea) || (z + 1 < side && seaShares[i + side] >= CoastShare != sea);
    }

    /// <summary>A bar in the map's lower left corner, a round number of blocks long and about a quarter of the map at most, with its length over it.</summary>
    private static void ScaleBar(SKCanvas canvas, int side, double blocksAcross)
    {
        const int margin = 8, thickness = 3, padding = 4, fontSize = 12;
        const double longestShare = 0.25;
        var tens = Math.Pow(10, Math.Floor(Math.Log10(blocksAcross * longestShare)));
        var blocks = new[] { 5, 2, 1 }.Select(times => times * tens).First(length => length <= blocksAcross * longestShare);
        var length = (float)(blocks / blocksAcross * side);
        var label = $"{blocks:0} blocks";
        using var font = new SKFont(SKTypeface.Default, fontSize);
        using var paint = new SKPaint { Color = new SKColor(0, 0, 0, 150), IsAntialias = true };
        var bottom = side - margin;
        canvas.DrawRect(margin - padding, bottom - thickness - fontSize - 2 * padding, Math.Max(length, font.MeasureText(label)) + 2 * padding, thickness + fontSize + 3 * padding, paint);
        paint.Color = SKColors.White;
        canvas.DrawRect(margin, bottom - thickness, length, thickness, paint);
        canvas.DrawText(label, margin, bottom - thickness - padding, SKTextAlign.Left, font, paint);
    }

    private static void Legend(SKCanvas canvas, PictureScale scale, int top, int width, IReadOnlyCollection<double> values, string when)
    {
        using var paint = new SKPaint();
        for (var x = 0; x < width; x++)
        {
            paint.Color = scale.Colour(scale.Low + (scale.High - scale.Low) * x / Math.Max(1, width - 1));
            canvas.DrawRect(x, top, 1, RampPixels, paint);
        }
        using var font = new SKFont(SKTypeface.Default, 13);
        using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        var first = top + RampPixels + LinePixels - 5;
        canvas.DrawText($"{scale.Low:0.##}", 2, first, SKTextAlign.Left, font, text);
        canvas.DrawText($"{scale.High:0.##}", width - 2, first, SKTextAlign.Right, font, text);
        canvas.DrawText($"{scale.Code}, {when}: {values.Min():0.##} to {values.Max():0.##} {scale.Unit}", 2, first + LinePixels, SKTextAlign.Left, font, text);
    }
}
