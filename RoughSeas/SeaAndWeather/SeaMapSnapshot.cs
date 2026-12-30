using System;
using System.Buffers.Binary;
using System.Linq;
using ProtoBuf;

namespace RoughSeas.SeaAndWeather;

[ProtoContract(SkipConstructor = true)]
public class SeaMapSnapshot
{
    public const string ModdataKey = "roughseas:seamap";
    public const int CurrentVersion = 10;

    private static readonly (Func<SeaSample, double> Read, double Scale)[] Fields =
    [
        (sample => sample.WindX, 100),
        (sample => sample.WindZ, 100),
        (sample => sample.StormPresence, 10000),
        (sample => sample.RainMmPerHour, 100),
        (sample => sample.WaveHeight, 100),
        (sample => sample.WavePeriod, 100),
        (sample => sample.CurrentX, 1000),
        (sample => sample.CurrentZ, 1000),
        (sample => sample.WaterCelsius, 100),
        (sample => sample.Depth, 10),
        (sample => sample.AirWarmth, 100),
        (sample => sample.StormRank, 1),
        (sample => sample.EverydayWaveHeight, 100),
        (sample => sample.EverydayWavePeriod, 100),
        (sample => sample.Clouds.LayerCover, 10000),
        (sample => sample.Clouds.LayerOpticalDepth, 10),
        (sample => sample.Clouds.CumulusCover, 10000),
        (sample => sample.Clouds.CumulusOpticalDepth, 10),
        (sample => sample.Clouds.CumulusMetres, 1),
        (sample => sample.Humidity, 100000)
    ];

    private static readonly Func<ConvectiveCell, double>[] CellFields =
    [
        cell => cell.X, cell => cell.Z, cell => cell.StartHours, cell => cell.VelocityX, cell => cell.VelocityZ, cell => cell.RadiusMetres,
        cell => cell.FuelMetres, cell => cell.RainHours, cell => cell.CutHours, cell => cell.EndHours, cell => cell.PeakMmPerHour,
        cell => cell.GustConstant, cell => cell.ColdKelvin, cell => cell.StrikesPerMinute, cell => cell.TopMetres, cell => cell.CloudKgPerSquareMetre, cell => cell.BaseMetres, cell => cell.TopHours
    ];

    private static readonly Func<LightRain, double>[] LightFields =
    [
        light => light.X, light => light.Z, light => light.VelocityX, light => light.VelocityZ, light => light.WidestRadiusMetres, light => light.StartHours,
        light => light.EndHours, light => light.MmPerHour, light => light.CloudKgPerSquareMetre
    ];

    [ProtoMember(1)] public int Version = CurrentVersion;
    [ProtoMember(2)] public int RegionX;
    [ProtoMember(3)] public int RegionZ;
    [ProtoMember(4)] public double TotalHours;
    [ProtoMember(5)] public int CellsPerSide;
    [ProtoMember(6)] public float RegionMps;
    [ProtoMember(7)] public byte[] Cells = [];
    [ProtoMember(8)] public long FirstWaveSlot;
    [ProtoMember(9)] public double[] WaveTowards = [];
    [ProtoMember(10)] public double[] WavePeriods = [];
    /// <summary>The downpours of the storms reaching the region before the snapshot goes stale, each one's numbers in a row.</summary>
    [ProtoMember(11)] public double[] StormCellValues = [];
    /// <summary>The light rain round them, likewise.</summary>
    [ProtoMember(12)] public double[] LightRainValues = [];

    public static SeaMapSnapshot Of(int regionX, int regionZ, double totalHours, double regionMps, int cellsPerSide, SeaSample[] samples,
        long firstWaveSlot = 0, WaveGeneration[]? generations = null, StormsNear? storms = null)
    {
        generations ??= [];
        storms ??= StormsNear.None;
        var cells = new byte[samples.Length * Fields.Length * sizeof(short)];
        for (var i = 0; i < samples.Length; i++)
        for (var field = 0; field < Fields.Length; field++)
        {
            var stored = Math.Clamp(Math.Round(Fields[field].Read(samples[i]) * Fields[field].Scale), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(cells.AsSpan((i * Fields.Length + field) * sizeof(short)), (short)stored);
        }
        return new SeaMapSnapshot
        {
            RegionX = regionX,
            RegionZ = regionZ,
            TotalHours = totalHours,
            CellsPerSide = cellsPerSide,
            RegionMps = (float)regionMps,
            Cells = cells,
            FirstWaveSlot = firstWaveSlot,
            WaveTowards = generations.Select(generation => generation.TowardRadians).ToArray(),
            WavePeriods = generations.Select(generation => generation.Period).ToArray(),
            StormCellValues = storms.Downpours.SelectMany(cell => CellFields.Select(read => read(cell))).ToArray(),
            LightRainValues = storms.Light.SelectMany(light => LightFields.Select(read => read(light))).ToArray()
        };
    }

    public SeaSample[] Samples()
    {
        var samples = new SeaSample[CellsPerSide * CellsPerSide];
        var values = new double[Fields.Length];
        for (var i = 0; i < samples.Length; i++)
        {
            for (var field = 0; field < Fields.Length; field++)
            {
                values[field] = BinaryPrimitives.ReadInt16LittleEndian(Cells.AsSpan((i * Fields.Length + field) * sizeof(short))) / Fields[field].Scale;
            }
            samples[i] = new SeaSample(values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7], values[8], values[9], values[10], values[11], values[12], values[13],
                new CloudCover(values[14], values[15], values[16], values[17], values[18]), values[19]);
        }
        return samples;
    }

    public StormsNear Storms() => new(
        (StormCellValues ?? []).Chunk(CellFields.Length).Select(v => new ConvectiveCell(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12],
            v[13], v[14], v[15], v[16], v[17])).ToArray(),
        (LightRainValues ?? []).Chunk(LightFields.Length).Select(v => new LightRain(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8])).ToArray());

    public WaveGeneration[] Generations() =>
        (WaveTowards ?? []).Zip(WavePeriods ?? [], (toward, period) => new WaveGeneration(toward, period)).ToArray();
}
