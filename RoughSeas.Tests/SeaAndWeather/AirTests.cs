using RoughSeas.SeaAndWeather;
using static RoughSeas.Tests.SeaAndWeather.AirBudget;

namespace RoughSeas.Tests.SeaAndWeather;

public class AirTests
{
    private const double Celsius = 20, VapourGrams = 10, UpperShare = 0.7;
    private const double StormDrawKg = 2;
    private const int LevelsAboveTheFoot = 3;

    private static Air Muggy()
    {
        var lower = new LowerAir(Celsius, VapourGrams / ConvectionPlace.Grams);
        return ConvectionPlace.Over(lower, ConvectionPlace.Aloft(Celsius, UpperShare, lower.Metres(ConvectionPlace.Sea, double.PositiveInfinity)));
    }

    private static double Below(Air air) => air.Upper.MetresAt(air.Upper.TopPascals(air.Upper.FootLevel + LevelsAboveTheFoot));

    private static double UpperVapourBelow(Air air, double metres) => air.Upper.Band(air.Upper.FootPascals, air.Upper.PascalsAt(metres)).Vapour;

    [Fact]
    public void GivesStormsTheWaterTheyDrawAndKeepsTheRest()
    {
        var air = Muggy();
        var before = AllWater(air);

        var given = air.TakeBelow(StormDrawKg, Below(air));

        Assert.Equal(StormDrawKg, given, precision: 9);
        Assert.Equal(before - StormDrawKg, AllWater(air), precision: 9);
    }

    [Fact]
    public void GivesStormsWaterFromBothLayersByWhatEachHoldsUnderTheHeight()
    {
        var air = Muggy();
        var metres = Below(air);
        var (lowerBefore, upperBefore) = (air.Lower.Humidity, UpperVapourBelow(air, metres));

        air.TakeBelow(StormDrawKg, metres);

        Assert.Equal(air.Lower.Humidity / lowerBefore, UpperVapourBelow(air, metres) / upperBefore, precision: 6);
    }

    [Fact]
    public void GivesNoMoreThanItHoldsUnderTheHeight()
    {
        const double moreThanAnyAirHolds = 1000;
        var air = Muggy();
        var metres = Below(air);
        var before = AllWater(air);

        var given = air.TakeBelow(moreThanAnyAirHolds, metres);

        Assert.Equal(before - given, AllWater(air), precision: 9);
        Assert.Equal(0, air.TakeBelow(moreThanAnyAirHolds, metres), precision: 9);
    }
}
