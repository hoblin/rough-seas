using RoughSeas.SeaAndWeather;
using Vintagestory.API.Util;

namespace RoughSeas.Tests.SeaAndWeather;

public class SeaMapSnapshotTests
{
    private static readonly SeaSample Gale = new(WindX: -18.37, WindZ: 7.21, StormPresence: 0.836, RainMmPerHour: 24.37, WaveHeight: 4.37, WavePeriod: 8.9,
        CurrentX: 0.412, CurrentZ: -0.077, WaterCelsius: 14.62, Depth: 0, AirWarmth: -3.4, StormRank: 2, EverydayWaveHeight: 1.85, EverydayWavePeriod: 6.4,
        Clouds: new CloudCover(LayerCover: 0.937, LayerOpticalDepth: 84.3, CumulusCover: 0.2, CumulusOpticalDepth: 31.6, CumulusMetres: 1240), Humidity: 0.01174);

    [Fact]
    public void CarriesEveryCellToTheClient()
    {
        var samples = Enumerable.Range(0, 16 * 16).Select(i => Gale with { WaveHeight = i * 0.01 }).ToArray();
        var sent = SerializerUtil.Deserialize<SeaMapSnapshot>(SerializerUtil.Serialize(SeaMapSnapshot.Of(3, -2, 1234.5, 11.2, 16, samples)));
        var received = sent.Samples();

        Assert.Equal((3, -2, 1234.5, 16), (sent.RegionX, sent.RegionZ, sent.TotalHours, sent.CellsPerSide));
        Assert.Equal(11.2, sent.RegionMps, 4);
        Assert.Equal(samples.Length, received.Length);
        Assert.All(Enumerable.Range(0, samples.Length), i => Assert.Equal(samples[i].WaveHeight, received[i].WaveHeight, 2));
    }

    [Fact]
    public void CarriesTheWavesOfEachSlotAroundTheSnapshot()
    {
        WaveGeneration[] generations = [new(0.3, 6.5), default, new(-2.1, 9.25)];
        var sent = SerializerUtil.Deserialize<SeaMapSnapshot>(SerializerUtil.Serialize(SeaMapSnapshot.Of(0, 0, 0, 0, 1, [Gale], 386, generations)));

        Assert.Equal(386, sent.FirstWaveSlot);
        Assert.Equal(generations, sent.Generations());
    }

    [Fact]
    public void KeepsEachValueToThePrecisionItNeeds()
    {
        var received = SeaMapSnapshot.Of(0, 0, 0, 0, 1, [Gale]).Samples()[0];

        Assert.Equal(Gale.WindX, received.WindX, 2);
        Assert.Equal(Gale.WindZ, received.WindZ, 2);
        Assert.Equal(Gale.StormPresence, received.StormPresence, 3);
        Assert.Equal(Gale.RainMmPerHour, received.RainMmPerHour, 2);
        Assert.Equal(Gale.WavePeriod, received.WavePeriod, 2);
        Assert.Equal(Gale.CurrentX, received.CurrentX, 3);
        Assert.Equal(Gale.CurrentZ, received.CurrentZ, 3);
        Assert.Equal(Gale.WaterCelsius, received.WaterCelsius, 2);
        Assert.Equal(Gale.AirWarmth, received.AirWarmth, 2);
        Assert.Equal(Gale.StormRank, received.StormRank);
        Assert.Equal(Gale.EverydayWaveHeight, received.EverydayWaveHeight, 2);
        Assert.Equal(Gale.EverydayWavePeriod, received.EverydayWavePeriod, 2);
        Assert.Equal(Gale.Clouds.LayerCover, received.Clouds.LayerCover, 3);
        Assert.Equal(Gale.Clouds.LayerOpticalDepth, received.Clouds.LayerOpticalDepth, 1);
        Assert.Equal(Gale.Clouds.CumulusCover, received.Clouds.CumulusCover, 3);
        Assert.Equal(Gale.Clouds.CumulusOpticalDepth, received.Clouds.CumulusOpticalDepth, 1);
        Assert.Equal(Gale.Clouds.CumulusMetres, received.Clouds.CumulusMetres, 0);
        Assert.Equal(Gale.Humidity, received.Humidity, 5);
    }

    [Fact]
    public void StaysWithinAFewKilobytesARegion()
    {
        const int stormyDaysDownpours = 20, bytes = 16000;
        var samples = Enumerable.Repeat(Gale, 16 * 16).ToArray();
        var storms = new StormsNear([.. Enumerable.Range(0, stormyDaysDownpours).Select(i => StormCells.Cell(x: i))], Light: []);

        Assert.True(SerializerUtil.Serialize(SeaMapSnapshot.Of(0, 0, 0, 0, 16, samples, storms: storms)).Length < bytes);
    }

    [Fact]
    public void CarriesTheShowersAndThunderstormsReachingTheRegion()
    {
        ConvectiveCell[] downpours =
        [
            new(X: 1234.5, Z: -987.25, StartHours: 10.5, VelocityX: 140, VelocityZ: -20, RadiusMetres: 4800, FuelMetres: 12500, RainHours: 10.9, CutHours: 11.1,
                EndHours: 11.3, PeakMmPerHour: 92.4, GustConstant: 180.2, ColdKelvin: 6.3, StrikesPerMinute: 1.02, TopMetres: 11200,
                CloudKgPerSquareMetre: 31.4, BaseMetres: 850, TopHours: 10.75)
        ];
        LightRain[] light = [new(X: 1201.5, Z: -960, VelocityX: 138, VelocityZ: -18, WidestRadiusMetres: 31000, StartHours: 11, EndHours: 13.5, MmPerHour: 1.8, CloudKgPerSquareMetre: 0.9)];
        var sent = SerializerUtil.Deserialize<SeaMapSnapshot>(SerializerUtil.Serialize(SeaMapSnapshot.Of(0, 0, 0, 0, 1, [Gale], storms: new StormsNear(downpours, light))));

        Assert.Equal(downpours, sent.Storms().Downpours);
        Assert.Equal(light, sent.Storms().Light);
    }

    [Fact]
    public void CarriesARegionWithNoStormsOrWaves()
    {
        var sent = SerializerUtil.Deserialize<SeaMapSnapshot>(SerializerUtil.Serialize(SeaMapSnapshot.Of(0, 0, 0, 0, 1, [Gale])));

        Assert.Empty(sent.Storms().Downpours);
        Assert.Empty(sent.Storms().Light);
        Assert.Empty(sent.Generations());
    }
}
