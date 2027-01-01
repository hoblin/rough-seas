using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RoughSeas.Tests.Storms;
using RoughSeas.Vessels;
using Vintagestory.API.Common;

namespace RoughSeas.Tests.Compat;

public class VanillaVarnishedCompatTests
{
    private static readonly JArray Patches = Load("compat-vanillavarnished.json");

    private static readonly (string Material, string VanillaWood)[] Woods =
    [
        ("varnished-oak", "oak"),
        ("varnished-pine", "pine"),
        ("varnished-ebony", "ebony"),
        ("varnished-purpleheart", "purpleheart"),
        ("varnished-acacia", "acacia"),
        ("oxidized-maple", "maple"),
        ("bleached-walnut", "walnut"),
        ("washed-redwood", "redwood"),
        ("sanded-ebony", "ebony"),
        ("varnished-baldcypress", "baldcypress"),
    ];

    public static TheoryData<int> Operations() => [.. Enumerable.Range(0, Patches.Count)];

    public static TheoryData<string, string> Variants()
    {
        var data = new TheoryData<string, string>();
        foreach (var (material, vanillaWood) in Woods) data.Add(material, vanillaWood);
        return data;
    }

    public static TheoryData<string, string, string> MirroredConfigs() => new()
    {
        { "boat-raft", "propulsion-vessels.json", "/behaviorConfigs/roughseas:propulsion" },
        { "boat-raft", "storms-vessels.json", "/behaviorConfigs/roughseas:seaforces" },
        { "boat-raft", "wind-vessels.json", "/behaviorConfigs/roughseas:windage" },
        { "boat-sailed", "storms-vessels.json", "/behaviorConfigs/roughseas:seaforces" },
        { "boat-sailed", "storms-vessels.json", "/behaviorConfigs/roughseas:bilge" },
        { "boat-sailed", "boats-drift.json", "/behaviorConfigs/roughseas:currentdrift" },
        { "boat-sailed", "wind-vessels.json", "/behaviorConfigs/roughseas:windage" },
        { "boat-sailed", "wind-vessels.json", "/behaviorConfigs/roughseas:sail" },
    };

    [Theory]
    [MemberData(nameof(Operations))]
    public void EveryPatchWaitsForVanillaVarnished(int at) =>
        Assert.Equal("vanillavarnished", Patches[at]["dependsOn"]?[0]?["modid"]?.Value<string>());

    [Theory]
    [MemberData(nameof(MirroredConfigs))]
    public void BoatConfigsMatchVanillaPhysics(string boat, string vanillaPatchFile, string path)
    {
        var vanilla = SingleOp(Load(vanillaPatchFile), $"game:entities/nonliving/{boat}.json", path)["value"]!.DeepClone();
        var varnished = SingleOp(Patches, $"vanillavarnished:entities/nonliving/{boat}.json", path)["value"]!.DeepClone();
        ((JObject)vanilla).Remove("sources");
        ((JObject)varnished).Remove("sources");

        Assert.True(JToken.DeepEquals(vanilla, varnished), $"{boat} {path} differs from {vanillaPatchFile}");
    }

    [Theory]
    [InlineData("boat-raft")]
    [InlineData("boat-sailed")]
    public void IntegrityPhysicsMatchesVanilla(string boat)
    {
        var vanilla = (JObject)SingleOp(Load("vessels-vanilla-boats.json"), $"game:entities/nonliving/{boat}.json", "/behaviorConfigs/roughseas:vesselintegrity")["value"]!;
        var varnished = (JObject)SingleOp(Patches, $"vanillavarnished:entities/nonliving/{boat}.json", "/behaviorConfigs/roughseas:vesselintegrity")["value"]!;

        foreach (var key in new[] { "model", "impactCapacity", "parts", "depthMetres", "depthVoxels", "shell", "waterplaneSquareMetres", "waterplaneSquareVoxels" })
        {
            Assert.True(JToken.DeepEquals(vanilla[key], varnished[key]), $"{boat} vesselintegrity.{key} differs from vanilla");
        }
    }

    [Fact]
    public void OarPatchMatchesVanilla()
    {
        var vanillaOar = Load("propulsion-oar.json");
        foreach (var path in new[] { "/attributes/roughseas:propulsion", "/tpHandTransform" })
        {
            var vanilla = SingleOp(vanillaOar, "game:itemtypes/tool/oar.json", path)["value"]!;
            var varnished = SingleOp(Patches, "vanillavarnished:itemtypes/tool/oar.json", path)["value"]!;
            Assert.True(JToken.DeepEquals(vanilla, varnished), $"oar {path} differs from propulsion-oar.json");
        }
    }

    [Fact]
    public void RaftOarRestMatchesVanilla()
    {
        var path = "/behaviorConfigs/rideableaccessories/wearableSlots/2/stepParentTo";
        var vanilla = SingleOp(Load("vessels-oar-rest.json"), "game:entities/nonliving/boat-raft.json", path)["value"]!;
        var varnished = SingleOp(Patches, "vanillavarnished:entities/nonliving/boat-raft.json", path)["value"]!;
        Assert.True(JToken.DeepEquals(vanilla, varnished));
    }

    [Fact]
    public void SeatsUseRiderOffsetAndHullSelectionBox()
    {
        var sailedSeats = (JArray)SingleOp(Patches, "vanillavarnished:entities/nonliving/boat-sailed.json", "/behaviorConfigs/creaturecarrier/seats")["value"]!;
        Assert.Equal(2, sailedSeats.Count);
        Assert.All(sailedSeats, seat =>
        {
            Assert.Null(seat["mountOffset"]);
            Assert.Equal(-0.5, seat["riderOffset"]?["x"]?.Value<double>());
        });
        Assert.Equal("HullAP", sailedSeats[1]["selectionBox"]?.Value<string>());

        var raftSeats = (JArray)SingleOp(Patches, "vanillavarnished:entities/nonliving/boat-raft.json", "/behaviorConfigs/creaturecarrier/seats")["value"]!;
        Assert.Equal(2, raftSeats.Count);
        Assert.All(raftSeats, seat =>
        {
            Assert.Null(seat["mountOffset"]);
            Assert.Null(seat["mountRotation"]);
            Assert.Equal(0.4, seat["bodyYawLimit"]?.Value<double>());
        });
        Assert.Equal("HullAP", raftSeats[0]["selectionBox"]?.Value<string>());

        var seatItem = (JObject)SingleOp(Patches, "vanillavarnished:itemtypes/wearable/boatseat.json", "/attributes/attachableToEntity/seatConfig")["value"]!;
        Assert.Null(seatItem["mountOffset"]);
        Assert.Equal(-0.5, seatItem["riderOffset"]?["x"]?.Value<double>());
        Assert.Equal(0.375, seatItem["riderOffset"]?["y"]?.Value<double>());
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void EveryWoodResolvesToItsVanillaSpeciesWithNoWarnings(string material, string vanillaWood)
    {
        var raw = JsonConvert.DeserializeObject<Dictionary<string, Material>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "materials.json")))!;
        var warnings = new List<string>();
        var table = new MaterialTable(raw, new RecordingLogger(warnings));

        Assert.Equal(table.Density($"wood-{vanillaWood}"), table.Density($"wood-{material}"));
        Assert.Equal(table.ModulusOfRupture($"wood-{vanillaWood}"), table.ModulusOfRupture($"wood-{material}"));
        Assert.Equal(table.Toughness($"wood-{vanillaWood}"), table.Toughness($"wood-{material}"));
        Assert.Empty(warnings);
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public void EveryVariantFloatsLikeItsVanillaWood(string material, string vanillaWood)
    {
        foreach (var boat in new[] { "boat-raft", "boat-sailed" })
        {
            var expected = Fixtures.Hull(boat, vanillaWood);
            var actual = Fixtures.Hull(boat, material);
            Assert.Equal(expected.Float(expected.Crewed()), actual.Float(actual.Crewed()));
        }

        var sailed = Fixtures.Hull("boat-sailed", material);
        var afloat = sailed.Float(sailed.Crewed());
        Assert.False(afloat.Sunk);
        Assert.True(afloat.FreeboardMetres > 0);
    }

    private static JArray Load(string name) => JArray.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, name)));

    private static JObject SingleOp(JArray patches, string file, string path) =>
        (JObject)patches.Single(op => op.Value<string>("file") == file && op.Value<string>("path") == path);

    private sealed class RecordingLogger(List<string> warnings) : LoggerBase
    {
        protected override void LogImpl(EnumLogType logType, string format, params object[] args)
        {
            if (logType == EnumLogType.Warning) warnings.Add(string.Format(format, args));
        }
    }
}
