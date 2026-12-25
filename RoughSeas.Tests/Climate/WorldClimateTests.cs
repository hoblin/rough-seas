using RoughSeas.Climate;
using Vintagestory.API.Datastructures;
using Vintagestory.ServerMods;

namespace RoughSeas.Tests.Climate;

public class WorldClimateTests
{
    private const long Seed = 1234;
    private const int Padding = 2;

    private static WorldClimate Climate(Func<int, int, IntDataMap2D?> loaded, Func<MapLayerBase?> generator) =>
        new(new RegionMaps(loaded, generator, ClimateFixtures.RegionSize / TerraGenConfig.climateMapScale, WorldClimate.Padding), ClimateFixtures.RegionSize);

    private static IntDataMap2D BuiltRegion(MapLayerBase layer, int regionX, int regionZ)
    {
        var pixels = ClimateFixtures.RegionSize / TerraGenConfig.climateMapScale;
        var size = pixels + 2 * Padding;
        return new IntDataMap2D
        {
            Data = layer.GenLayer(regionX * pixels - Padding, regionZ * pixels - Padding, size, size),
            Size = size,
            TopLeftPadding = Padding,
            BottomRightPadding = Padding
        };
    }

    [Fact]
    public void ReadsABuiltRegionsOwnClimate()
    {
        var map = new IntDataMap2D { Data = Enumerable.Repeat(128 << 16 | 100 << 8, 20 * 20).ToArray(), Size = 20, TopLeftPadding = 2, BottomRightPadding = 2 };
        var climate = Climate((_, _) => map, () => throw new InvalidOperationException("a loaded region asks no generator"));

        var (celsius, rainfall) = climate.At(1000.5, 1300.25);

        Assert.Equal(10.12, celsius, 2);
        Assert.Equal(0.392, rainfall, 3);
    }

    [Fact]
    public void GivesAnUnbuiltRegionTheClimateTheWorldWillBuildThere()
    {
        var layer = ClimateFixtures.ClimateLayer(Seed);
        var built = Climate((x, z) => BuiltRegion(layer, x, z), () => null);
        var unbuilt = Climate((_, _) => null, () => ClimateFixtures.ClimateLayer(Seed));
        var places = Enumerable.Range(0, 200).Select(i => (X: 500000.0 + i * 173.3, Z: 500000.0 + i * 97.1));

        Assert.All(places, place => Assert.Equal(built.At(place.X, place.Z), unbuilt.At(place.X, place.Z)));
    }

    [Fact]
    public void ChangesRainfallSmoothlyAcrossRegions()
    {
        var climate = ClimateFixtures.Climate(Seed);
        var steps = Enumerable.Range(0, 4096).Select(i => climate.At(500000 + i, 500000).Rainfall).ToArray();

        Assert.All(steps.Zip(steps.Skip(1)), pair => Assert.True(Math.Abs(pair.First - pair.Second) < 0.01));
    }
}
