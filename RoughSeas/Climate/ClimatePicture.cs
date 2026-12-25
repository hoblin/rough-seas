using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SkiaSharp;

namespace RoughSeas.Climate;

public abstract class PictureLayer(string code, string unit, double low, double high)
{
    public static readonly PictureLayer[] All = [new UsualTemperature(), new SeasonalSwing(), new SeaReach(), new SeaShareLayer(), new GroundWetness(), new LandHeight()];

    public string Code => code;
    public string Unit => unit;
    public double Low => low;
    public double High => high;

    public abstract double Value(ClimateMap map, ClimateCell cell, double yearRel);

    public virtual SKColor Colour(double value) => Ramp(Math.Clamp((value - low) / (high - low), 0, 1), Cool);

    protected static readonly SKColor[] Cool = [new(68, 1, 84), new(59, 82, 139), new(33, 145, 140), new(94, 201, 98), new(253, 231, 37)];
    protected static readonly SKColor[] Thermal = [new(49, 54, 149), new(116, 173, 209), new(255, 255, 191), new(244, 109, 67), new(165, 0, 38)];

    protected static SKColor Ramp(double share, SKColor[] stops)
    {
        var at = share * (stops.Length - 1);
        var index = Math.Min((int)at, stops.Length - 2);
        var (from, to, t) = (stops[index], stops[index + 1], at - index);
        return new SKColor((byte)(from.Red + (to.Red - from.Red) * t), (byte)(from.Green + (to.Green - from.Green) * t), (byte)(from.Blue + (to.Blue - from.Blue) * t));
    }
}

public class UsualTemperature() : PictureLayer("temperature", "°C", -30, 40)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => map.UsualCelsius(cell, yearRel);

    public override SKColor Colour(double value) => Ramp(Math.Clamp((value - Low) / (High - Low), 0, 1), Thermal);
}

public class SeasonalSwing() : PictureLayer("season", "°C from the yearly mean", -25, 25)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => map.SwingCelsius(cell, yearRel);

    public override SKColor Colour(double value) => Ramp(Math.Clamp((value - Low) / (High - Low), 0, 1), Thermal);
}

public class SeaReach() : PictureLayer("reach", "share of the sea's air", 0, 1)
{
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => cell.Maritime;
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
    public override double Value(ClimateMap map, ClimateCell cell, double yearRel) => cell.GroundMetres;
}

public class ClimatePicture(ClimateMap map)
{
    private const int PixelsPerCell = 4;
    private const int RampPixels = 16;
    private const int LinePixels = 18;
    private const int LegendPixels = RampPixels + 2 * LinePixels;
    private const double CoastShare = 0.5;

    public string Draw(PictureLayer layer, double centreX, double centreZ, int radiusBlocks, double yearRel, string when, string folder, string name)
    {
        var cellMap = map.Static;
        var (centreCellX, centreCellZ) = cellMap.CellOf(centreX, centreZ);
        var radius = radiusBlocks / cellMap.CellBlocks;
        var side = 2 * radius + 1;
        var cells = new ClimateCell[side * side];
        Parallel.For(0, side, z =>
        {
            for (var x = 0; x < side; x++) cells[z * side + x] = cellMap.Cell(centreCellX - radius + x, centreCellZ - radius + z);
        });
        var values = cells.Select(cell => layer.Value(map, cell, yearRel)).ToArray();

        using var bitmap = new SKBitmap(side * PixelsPerCell, side * PixelsPerCell + LegendPixels);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Black);
        using var paint = new SKPaint();
        for (var i = 0; i < cells.Length; i++)
        {
            paint.Color = Coast(cells, side, i) ? SKColors.Black : layer.Colour(values[i]);
            canvas.DrawRect(i % side * PixelsPerCell, i / side * PixelsPerCell, PixelsPerCell, PixelsPerCell, paint);
        }
        paint.Color = SKColors.White;
        canvas.DrawRect(radius * PixelsPerCell + 1, radius * PixelsPerCell + 1, PixelsPerCell - 2, PixelsPerCell - 2, paint);
        Legend(canvas, layer, side * PixelsPerCell, side * PixelsPerCell, values, when);

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, name);
        using var file = File.Create(path);
        bitmap.Encode(file, SKEncodedImageFormat.Png, 100);
        return path;
    }

    private static bool Coast(ClimateCell[] cells, int side, int i)
    {
        var sea = cells[i].SeaShare >= CoastShare;
        var (x, z) = (i % side, i / side);
        return (x + 1 < side && cells[i + 1].SeaShare >= CoastShare != sea) || (z + 1 < side && cells[i + side].SeaShare >= CoastShare != sea);
    }

    private static void Legend(SKCanvas canvas, PictureLayer layer, int top, int width, IReadOnlyCollection<double> values, string when)
    {
        using var paint = new SKPaint();
        for (var x = 0; x < width; x++)
        {
            paint.Color = layer.Colour(layer.Low + (layer.High - layer.Low) * x / Math.Max(1, width - 1));
            canvas.DrawRect(x, top, 1, RampPixels, paint);
        }
        using var font = new SKFont(SKTypeface.Default, 13);
        using var text = new SKPaint { Color = SKColors.White, IsAntialias = true };
        var first = top + RampPixels + LinePixels - 5;
        canvas.DrawText($"{layer.Low:0.##}", 2, first, SKTextAlign.Left, font, text);
        canvas.DrawText($"{layer.High:0.##}", width - 2, first, SKTextAlign.Right, font, text);
        canvas.DrawText($"{layer.Code}, {when}: {values.Min():0.##} to {values.Max():0.##} {layer.Unit}", 2, first + LinePixels, SKTextAlign.Left, font, text);
    }
}
