using System;
using System.Collections.Generic;
using System.Linq;
using RoughSeas.Floating;
using RoughSeas.SeaAndWeather;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace RoughSeas.Storms;

public class StormLightning(StormsModSystem storms, SeaWeatherSystem sea, ICoreServerAPI sapi)
{
    private const int SpotTries = 8;
    private const int ThunderstormSamples = 32;

    private WeatherSystemServer weather = null!;
    private SeaClock.Watch watch = null!;

    private LightningConfig Config => storms.Config.Lightning;

    public void Start()
    {
        weather = sapi.ModLoader.GetModSystem<WeatherSystemServer>();
        weather.OnLightningImpactBegin += DrawToMast;
        watch = sea.Clock.StartWatch();
        sapi.Event.RegisterGameTickListener(_ => Strike(), (int)(storms.Config.TickSeconds * 1000));
    }

    private void Strike()
    {
        var lap = watch.Lap();
        var seconds = lap.Seconds;
        if (!Mechanic.Lightning.On(sapi.World)) return;

        using var _ = storms.Budget.Measure();
        var rand = sapi.World.Rand;
        var rolledNear = new List<Vec3d>();
        foreach (var player in sapi.World.AllOnlinePlayers)
        {
            var pos = player.Entity?.Pos.XYZ;
            if (pos == null || rolledNear.Any(rolled => rolled.HorizontalSquareDistanceTo(pos) < Config.RangeBlocks * Config.RangeBlocks)) continue;

            rolledNear.Add(pos);
            StrikeUnderThunderstorms(pos, lap.Hours, player.PlayerName);
            var presence = sea.At(pos.X, pos.Z).StormPresence;
            if (presence < Config.MinPresence || !WarmEnough(pos.AsBlockPos)) continue;

            for (var strikes = Poisson(Config.StrikesPerMinute * seconds / 60 * presence, rand); strikes > 0; strikes--)
            {
                if (Spot(pos.X, pos.Z) is not { } spot) continue;

                storms.Log("lightning in a storm at {0:F0}% presence, near {1}, at {2:F0} {3:F0} {4:F0}", presence * 100, player.PlayerName, spot.X, spot.Y, spot.Z);
                weather.SpawnLightningFlash(spot);
            }
        }
    }

    /// <summary>
    /// Strikes from the thunderstorms round a player, as many as the map's ground strikes over the range give, each at a
    /// spot drawn by how thickly they fall there, where the air there is warm enough for vanilla's lightning.
    /// </summary>
    private void StrikeUnderThunderstorms(Vec3d pos, double hours, string near)
    {
        var rand = sapi.World.Rand;
        var spots = new (double X, double Z, double Flashes, double Chill)[ThunderstormSamples];
        var total = 0.0;
        for (var i = 0; i < spots.Length; i++)
        {
            var angle = rand.NextDouble() * GameMath.TWOPI;
            var distance = Math.Sqrt(rand.NextDouble()) * Config.RangeBlocks;
            var (x, z) = (pos.X + Math.Cos(angle) * distance, pos.Z + Math.Sin(angle) * distance);
            var sample = sea.Source.Sample(x, z);
            spots[i] = (x, z, sample.Flashes, sample.ChillKelvin);
            total += sample.Flashes;
        }
        if (total <= 0) return;
        var rangeKm = Config.RangeBlocks * sea.BlockMetres / 1000;
        for (var strikes = Poisson(total / spots.Length * Math.PI * rangeKm * rangeKm * hours, rand); strikes > 0; strikes--)
        {
            var spot = Drawn(spots, rand.NextDouble() * total);
            var ground = Math.Max(sapi.World.SeaLevel, sapi.World.BlockAccessor.GetRainMapHeightAt((int)spot.X, (int)spot.Z));
            if (!WarmEnough(new BlockPos((int)spot.X, ground, (int)spot.Z, Dimensions.NormalWorld), spot.Chill)) continue;
            storms.Log("lightning from a thunderstorm, {0:F2} strikes a km² an hour, near {1}, at {2:F0} {3} {4:F0}", spot.Flashes, near, spot.X, ground, spot.Z);
            weather.SpawnLightningFlash(new Vec3d(spot.X, ground, spot.Z));
        }
    }

    private static (double X, double Z, double Flashes, double Chill) Drawn((double X, double Z, double Flashes, double Chill)[] spots, double pick)
    {
        foreach (var spot in spots)
        {
            pick -= spot.Flashes;
            if (pick <= 0) return spot;
        }
        return spots[^1];
    }

    private static int Poisson(double mean, Random rand)
    {
        var strikes = 0;
        for (var waited = -Math.Log(1 - rand.NextDouble()); waited < mean; waited -= Math.Log(1 - rand.NextDouble())) strikes++;
        return strikes;
    }

    private Vec3d? Spot(double x, double z)
    {
        var rand = sapi.World.Rand;
        for (var i = 0; i < SpotTries; i++)
        {
            var angle = rand.NextDouble() * GameMath.TWOPI;
            var distance = Math.Sqrt(rand.NextDouble()) * Config.RangeBlocks;
            var spotX = x + Math.Cos(angle) * distance;
            var spotZ = z + Math.Sin(angle) * distance;
            if (sea.At(spotX, spotZ).StormPresence < Config.MinPresence) continue;

            var ground = Math.Max(sapi.World.SeaLevel, sapi.World.BlockAccessor.GetRainMapHeightAt((int)spotX, (int)spotZ));
            return new Vec3d(spotX, ground, spotZ);
        }
        return null;
    }

    /// <summary>Whether the air is warm enough for vanilla's lightning, read before the chill of the storm that strikes.</summary>
    private bool WarmEnough(BlockPos pos, double chillKelvin = 0) =>
        sapi.World.BlockAccessor.GetClimateAt(pos, EnumGetClimateMode.NowValues)?.Temperature + chillKelvin >= Config.MinCelsius;

    private void DrawToMast(ref Vec3d impactPos, ref EnumHandling handling)
    {
        if (!Mechanic.Lightning.On(sapi.World)) return;

        var reach = (float)(Config.AttractBlocksPerMastMetre * Config.TallestMastMetres);
        var impact = impactPos;
        var mast = sapi.World.GetEntitiesAround(impact, reach, reach, Masted)
            .Select(vessel => (vessel, distance: vessel.Pos.HorDistanceTo(impact)))
            .Where(near => near.distance <= Attraction(near.vessel))
            .OrderBy(near => near.distance)
            .Select(near => near.vessel)
            .FirstOrDefault();
        if (mast == null) return;

        impactPos = mast.Pos.XYZ.Add(0, mast.GetBehavior<EntityBehaviorSeaForces>()!.MastMetres, 0);
        storms.Log(mast, "its mast draws lightning from {0:F0} blocks away", mast.Pos.HorDistanceTo(impact));
    }

    private static bool Masted(Entity entity) => entity.GetBehavior<EntityBehaviorSeaForces>()?.MastMetres > 0;

    private double Attraction(Entity vessel) => vessel.GetBehavior<EntityBehaviorSeaForces>()!.MastMetres * Config.AttractBlocksPerMastMetre;
}
