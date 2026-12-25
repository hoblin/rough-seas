using Newtonsoft.Json;
using RoughSeas.Soundscape;

namespace RoughSeas.Tests.Soundscape;

public class BedsTests
{
    private static readonly SoundscapeConfig Shipped =
        JsonConvert.DeserializeObject<SoundscapeConfig>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "soundscape.json")))!;

    [Theory]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(13)]
    [InlineData(30)]
    public void KeepsTheSeaAtItsLevelThroughEveryCrossfade(double windMps)
    {
        var volumes = Shipped.Beds.Mix(windMps);
        var power = Math.Sqrt(volumes.Select((volume, i) => Math.Pow(volume * Math.Pow(10, Shipped.Beds.Loops[i].Lufs / 20), 2)).Sum());
        Assert.Equal(Curve.At(Shipped.Beds.Lufs, windMps), 20 * Math.Log10(power), 6);
    }

    [Fact]
    public void FadesFromTheModerateBedToTheStormBedAsTheWindRises()
    {
        var moderate = Shipped.Beds.Mix(8);
        var storm = Shipped.Beds.Mix(20);
        Assert.True(moderate[0] > moderate[^1]);
        Assert.True(storm[^1] > storm[0]);
    }

    [Fact]
    public void RisesOutOfTheCalmWithTheWindInsteadOfStartingAtFullLevel()
    {
        var levels = new[] { 3.2, 4, 5, 6 }.Select(wind => Shipped.Beds.Mix(wind)[0]).ToArray();
        Assert.True(levels[0] < 0.1 * levels[^1], $"the bed starts at {levels[0]:F3} against {levels[^1]:F3} once the sea is moderate");
        Assert.Equal(levels.Order(), levels);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void PlaysNoBedInACalm(double windMps) => Assert.All(Shipped.Beds.Mix(windMps), volume => Assert.Equal(0, volume));

    [Fact]
    public void LeavesTheBedsSilentWhenNoLoopIsMeantToPlay()
    {
        var beds = new BedsConfig { Lufs = [[0, -20]], Loops = [new BedConfig { Share = [[0, 0]] }] };
        Assert.Equal([0.0], beds.Mix(2));
    }

    [Fact]
    public void NeverAsksALoopForMoreThanItsFileCanPlay()
    {
        for (var wind = 0.0; wind <= 55; wind += 0.5)
        {
            Assert.All(Shipped.Beds.Mix(wind), volume => Assert.True(volume <= 1 + 1e-9, $"a bed loop asks for {volume:F2} in a {wind} m/s wind"));
        }
    }
}
