using RoughSeas.SeaAndWeather;

namespace RoughSeas.Tests.SeaAndWeather;

public class ConvectionTests
{
    private const double Sea = 101325;

    private static readonly ConvectionConfig Config = Fixtures.Config().Convection;
    private static readonly Column Column = new(Config.Column);
    private static readonly Globe Globe = new(_ => 45, Fixtures.BlockMetres);

    private sealed record Place(double ColumnCelsius = 23, double Humidity = 0.014, double SeaShare = 0, double WaterCelsius = 20,
        double Daytime = 5, double DaytimeHourBefore = 4, double LiftMps = 0.01, double SteerX = 8, double SteerZ = 0)
    {
        public Convection Convection() => new(Config, Fixtures.Config().Air, Column,
            (_, _, _) => new AirSample(0, Humidity), (_, _, _) => ColumnCelsius, (_, _) => SeaShare, (_, _, _) => WaterCelsius,
            (_, _, hours) => hours == 0 ? Daytime : DaytimeHourBefore, (_, _, _) => 0, (_, _, _) => LiftMps, (_, _, _) => (SteerX, SteerZ), (_, _, _) => (4, 0));

        public CellLife Life() => new(Config, Fixtures.Config().Air, Globe, Convection());

        public ConvectiveStorm? Storm(double renewal = 0) => Life().Live((0, 0, 0), 0, 0, 0, 0, renewal);

        public ConvectiveCell Cell() => Life().Cell(Convection().At(0, 0, 0), 0, 0, 0);
    }

    private static readonly Place MuggyAfternoon = new();

    [Fact]
    public void SaturatesAirAtTwentyDegreesWithFourteenAndAHalfGramsOfVapourAKilogram()
    {
        Assert.Equal(0.0145, Moisture.Saturation(20, Sea), 4);
    }

    [Fact]
    public void FindsAThunderstormsBuoyancyInWarmHumidAirUnderTheStandardColumn()
    {
        var sounding = Column.Lift(28, 0.014, Sea, 23, 0.014, 0);

        Assert.InRange(sounding.LclMetres, 1000, 1150);
        Assert.InRange(sounding.Cape, 2000, 3200);
        Assert.InRange(sounding.ElMetres, 10000, 12000);
    }

    [Fact]
    public void FindsNoBuoyancyInTheTropicsForAirNoWarmerOrDamperThanTheBoundaryLayersOwn()
    {
        Assert.False(Column.Lift(28, 0.020, Sea, 28, 0.020, 1).Deep);
    }

    [Fact]
    public void FindsBuoyancyInTheTropicsForSurfaceAirOverWaterWarmerThanTheAir()
    {
        Assert.InRange(Column.Lift(30, 0.020, Sea, 28, 0.020, 1).Cape, 200, 2500);
    }

    [Fact]
    public void FindsNoBuoyancyInHalfSaturatedAirNoWarmerThanTheColumn()
    {
        Assert.False(Column.Lift(25, 0.010, Sea, 25, 0.010, 0).Deep);
    }

    [Fact]
    public void SinksDryAirToItsWetBulbTemperature()
    {
        Assert.InRange(Column.Lift(35, 0.006, Sea, 28, 0.006, 0).WetBulbCelsius, 17, 19.5);
    }

    [Fact]
    public void KicksAParcelByAKelvinWhereTheAirRisesACentimetreASecondFasterThanTheThreshold()
    {
        Assert.Equal(1, Config.Trigger.Kelvin(0.03, 2000), 2);
    }

    [Fact]
    public void HoldsAParcelBackWhereTheAirSinks()
    {
        Assert.True(Config.Trigger.Kelvin(-0.02, 1000) < 0);
    }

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

        Assert.True(cell.GustFrontMps(cell.CutHours) < cell.GustFrontMps(cell.RainHours + 0.01));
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
    public void GrowsFromASeedThatFindsFood()
    {
        Assert.NotNull(MuggyAfternoon.Storm());
    }

    [Fact]
    public void FadesFromASeedInDryAir()
    {
        Assert.Null((MuggyAfternoon with { Humidity = 0.006 }).Storm());
    }

    [Fact]
    public void RebuildsNoFuelUnderAHighsSinkingAirAtNight()
    {
        var night = MuggyAfternoon with { Daytime = 2, DaytimeHourBefore = 2.5, LiftMps = -0.02 };

        Assert.True(night.Convection().At(0, 0, 0).RebuildKelvinPerHour < 0);
        Assert.Null(night.Storm(renewal: 0.01));
    }

    [Fact]
    public void RebuildsFuelFasterAsTheDayHeatsTheLand()
    {
        var morning = MuggyAfternoon.Convection().At(0, 0, 0).RebuildKelvinPerHour;
        var evening = (MuggyAfternoon with { DaytimeHourBefore = 5.5 }).Convection().At(0, 0, 0).RebuildKelvinPerHour;

        Assert.True(morning > evening);
    }
}
