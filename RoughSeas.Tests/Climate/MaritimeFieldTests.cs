using RoughSeas.Climate;
using RoughSeas.Tests.SeaAndWeather;

namespace RoughSeas.Tests.Climate;

public class MaritimeFieldTests
{
    private const double CellKm = 102.4;

    private static MaritimeField Field(Func<int, int, double> seaShare) => new((x, z) => seaShare((int)Math.Floor(x), (int)Math.Floor(z)), Fixtures.ClimateConfig().Map, CellKm);

    private static MaritimeField WestOcean() => Field((x, _) => x < 0 ? 1 : 0);

    [Fact]
    public void GivesTheOpenOceanAllTheSeasAir()
    {
        Assert.Equal(1, Field((_, _) => 1).At(5, -3), 6);
    }

    [Fact]
    public void GivesLandWithNoSeaInReachNone()
    {
        Assert.Equal(0, Field((_, _) => 0).At(5, -3), 6);
    }

    [Fact]
    public void GivesAStraightCoastHalfTheSeasAir()
    {
        var field = WestOcean();
        Assert.Equal(0.5, (field.At(-1, 0) + field.At(0, 0)) / 2, 2);
    }

    [Fact]
    public void LosesTheSeasAirInland()
    {
        var field = WestOcean();
        Assert.Equal(0.4, field.At(10, 0), 1);
        Assert.Equal(0.1, field.At(60, 0), 1);
    }

    [Fact]
    public void GivesEveryCellTheSameAnswerWhateverWasAskedBefore()
    {
        var asked = WestOcean();
        asked.At(40, 7);
        Assert.Equal(WestOcean().At(3, 2), asked.At(3, 2));
    }
}
