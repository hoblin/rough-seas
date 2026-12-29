using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.ConvectionPlace;

namespace RoughSeas.Tests.SeaAndWeather;

public class CellLifeTests
{
    [Fact]
    public void LivesAsLongAsAByersBrahamCell()
    {
        var cell = MuggyAfternoon.Cell();

        Assert.InRange((cell.EndHours - cell.StartHours) * 60, 30, 60);
    }

    [Fact]
    public void AdvancesItsGustFrontAsFastAsObservedGustFronts()
    {
        Assert.InRange(MuggyAfternoon.Cell().StrongestGustMps, 5, 15);
    }

    [Fact]
    public void SlowsItsGustFrontAsItSpreads()
    {
        var cell = MuggyAfternoon.Cell();

        Assert.InRange(cell.GustFrontMps(cell.CutHours) / cell.StrongestGustMps, 0.7, 0.8);
    }

    [Fact]
    public void BlowsItsOutflowAwayFromItsMiddleAndNothingAheadOfItsGustFront()
    {
        var cell = MuggyAfternoon.Cell();
        var front = cell.GustFrontMetres(cell.CutHours);

        Assert.True(cell.Outflow(front * 0.9, 0, cell.CutHours).X > 0);
        Assert.Equal((0.0, 0.0), cell.Outflow(front * 1.1, 0, cell.CutHours));
    }

    [Fact]
    public void BringsColdAirBehindItsGustFrontAndNoneAheadOfIt()
    {
        var cell = MuggyAfternoon.Cell();
        var front = cell.GustFrontMetres(cell.CutHours);

        Assert.InRange(cell.Cooling(front - cell.RadiusMetres, cell.CutHours), 5, 7);
        Assert.Equal(0, cell.Cooling(front * 1.1, cell.CutHours));
    }

    [Fact]
    public void BlowsAColdGustFrontFromAShowerInColdAirOverAWarmSea()
    {
        var cell = new ConvectionPlace(ColumnCelsius: 2, Humidity: 0.0031, SeaShare: 1, WaterCelsius: 12).Cell();

        Assert.True(cell.StrongestGustMps > 3);
    }

    [Fact]
    public void RainsOnlyHalfOfWhatAShallowShowersCloudCondenses()
    {
        var cell = new ConvectionPlace(ColumnCelsius: 2, Humidity: 0.0031, SeaShare: 1, WaterCelsius: 12).Cell();
        var millimetres = cell.RainMmPerHour(0, (cell.RainHours + cell.CutHours) / 2) * (cell.CutHours - cell.RainHours + (cell.EndHours - cell.CutHours) / 2);

        Assert.InRange(millimetres, 3.4, 3.9);
    }

    [Fact]
    public void RainsLessAsItRainsOut()
    {
        var cell = MuggyAfternoon.Cell();
        var rainingOut = (cell.CutHours + cell.EndHours) / 2;

        Assert.True(cell.RainMmPerHour(0, rainingOut) < cell.RainMmPerHour(0, cell.CutHours - 0.01));
        Assert.Equal(0, cell.RainMmPerHour(0, cell.EndHours));
    }

    [Fact]
    public void StrikesFiveTimesAsOftenOverLandAsOverTheSea()
    {
        var land = MuggyAfternoon.Cell().FlashesPerMinute;
        var sea = (MuggyAfternoon with { SeaShare = 1, WaterCelsius = 28 }).Cell().FlashesPerMinute;

        Assert.Equal(5.24, land / sea, 2);
    }

    [Fact]
    public void MovesWithTheWindOfTheLayerThatSteersIt()
    {
        Assert.Equal(144, MuggyAfternoon.Cell().VelocityX, 6);
    }

    [Fact]
    public void GrowsFromASeedThatFindsFoodIntoAThunderstorm()
    {
        Assert.Equal(ConvectiveKind.Thunderstorm, MuggyAfternoon.Chain()!.Kind(Config));
    }

    [Fact]
    public void FadesFromASeedInDryAir()
    {
        Assert.Null((MuggyAfternoon with { Humidity = 0.006 }).Chain());
    }

    [Fact]
    public void GrowsNoCellWhereTheAirSinks()
    {
        Assert.Null((MuggyAfternoon with { LiftMps = -0.05 }).Chain());
    }

    [Fact]
    public void GrowsOnlyAsOftenAsTheWeatherRebuildsItsFuel()
    {
        Assert.NotNull(MuggyAfternoon.Chain(renewal: 0));
        Assert.Null(MuggyAfternoon.Chain(renewal: 0.99));
    }

    [Fact]
    public void GrowsSeveralChainsInASquareUnderACoolColumn()
    {
        var cool = MuggyAfternoon with { ColumnCelsius = 10, Humidity = 0.006 };

        Assert.NotNull(cool.Chain(renewal: 1.5));
        Assert.Null(cool.Chain(renewal: 2.5));
    }

    [Fact]
    public void GrowsAChainOfManyCellsMoreRarelyThanItsFirstCellAlone()
    {
        Assert.True(MuggyAfternoon.Chain(kept: 0)!.Cells.Length > 1);
        Assert.Null(MuggyAfternoon.Chain(kept: 0.5));
    }

    [Fact]
    public void SetsOffADaughterAtItsGustFrontDownshear()
    {
        var cells = MuggyAfternoon.Chain()!.Cells;
        var (cutX, cutZ) = cells[0].At(cells[0].CutHours);

        Assert.True(cells.Length > 1);
        Assert.Equal(cells[0].CutHours, cells[1].StartHours);
        Assert.True(cells[1].X > cutX);
        Assert.Equal(cutZ, cells[1].Z, 6);
    }

    [Fact]
    public void KeepsItsDaughtersAndItsSpeedInAFastWind()
    {
        var cells = (MuggyAfternoon with { SteerX = 20 }).Chain()!.Cells;

        Assert.True(cells.Length > 1);
        Assert.Equal(360, cells[0].VelocityX, 6);
    }

    [Fact]
    public void NamesAChainThatStrikesAThunderstormOneWhoseGustFrontRisesBy8MpsASquallAndAnyOtherAShower()
    {
        ConvectiveCell Cell(double gustMps, double flashesPerMinute) =>
            new(0, 0, 0, 0, 0, 5000, 12000, 1, 2, 3, 80, gustMps * Math.Cbrt(5000), 0, 6, flashesPerMinute, 10000, 0);
        ConvectiveKind Kind(ConvectiveCell cell) => new CellChain((0, 0, 0, 0), 0, [cell]).Kind(Config);

        Assert.Equal(ConvectiveKind.Thunderstorm, Kind(Cell(10, 1)));
        Assert.Equal(ConvectiveKind.Squall, Kind(Cell(10, 0)));
        Assert.Equal(ConvectiveKind.Shower, Kind(Cell(5, 0)));
    }

    [Fact]
    public void LetsAChainGoAfterSixHours()
    {
        var chain = MuggyAfternoon.Chain()!;

        Assert.InRange(chain.DiesHours, 5, 6);
    }
}
