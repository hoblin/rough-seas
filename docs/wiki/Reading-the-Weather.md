Rough Seas doesn't replace the game's weather; it drives it. Vanilla's weather system still answers every question about the wind and the rain. We set what it answers, from our model, through the same events and calls vanilla uses for itself. So read the weather as you would in vanilla, and you read ours. This page is for a mod that reads or changes the wind, the rain or the temperature.

## Read it as you would in vanilla

- **Wind.** `BlockAccessor.GetWindSpeedAt(pos)` returns the wind there, through the same `OnGetWindSpeed` event as in vanilla. Vanilla's wind has a strength and no direction, so it fills X alone. Ours has a direction, so we fill X toward east and Z toward south. If your mod reads X as the strength, read the vector's length instead; it is the same strength vanilla would give.
- **Units.** 1.0 is 25 m/s, a storm on the Beaufort scale; vanilla's own `storm` pattern blows at 1.0 and its `mediumbreeze` at 0.3, so ours land on the scale you already know. Above sea level vanilla caps the wind at 1.5; ours isn't capped there, so a hurricane goes past it.
- **Rain.** Our rain falls from our model's clouds: the rain of moist air rising, in lows, where the trade winds meet and on windward slopes, and the rain of showers and thunderstorms, which grow where warm moist air near the ground can rise; a place gets the two together. We write it into the same values vanilla writes its own: `GetClimateAt(pos)` gives the rain falling there as `Rainfall` and the cloud as `RainCloudOverlay`, and `WeatherSystemBase.GetPrecipitation(pos)` the rain alone. Only dates within a day of now get ours. A date further off, as vanilla's catch-up for crops and snow asks after an absence, gets vanilla's own rain.
- **Temperature.** Ours, through vanilla's own formula. `GetClimateAt(pos)` gives the place's yearly mean, as worldgen laid it down, our season around it, and the warmth or cold the wind brings. The season swings wide inland, narrow and later on the sea, and between them on a coast by its share of sea. The wind's part is the air's own temperature less the place's usual one: a wind off the sea mild, one off a winter continent or from the pole cold, and behind a thunderstorm's gust front the cold air its rain brought down. We take the place of vanilla's seasonal term and add the wind's part; vanilla's day and night, its noise and every mod's shift lie on ours as they lay on vanilla's. Only dates within a day of now get the wind's part: a date further off gets the season alone. Worldgen reads the temperature as before (`WorldGenValues`), so the world is built from vanilla's. A mod that shifts the temperature shifts where our storms snow and where they thunder, the belts of wind, and how strong our lows grow.

Wind direction, waves and currents have no place in vanilla; read them from our own code, on [Reading the sea](Reading-the-Sea).

## What moves our sea

Our model of the pressure, the wind, the storms and the waves stands on two things it never changes: the world as worldgen built it, and its climate as the game computes it. A mod that changes those changes our sea:

- **Temperature**, moved by any mod, through the game's own climate: the belts of wind, which follow the contrast from the equator to the pole; how strong our lows grow, which follows the contrast around them; whether a storm snows or thunders; and how much the day warms the land, which sets off showers and thunderstorms: a mod that changes the day's swing changes them, one that shifts the whole day does not. Our model reads the temperature without the wind's part, so the weather never feeds on itself.
- **The world's climate as worldgen laid it down**, under the world's precipitation and temperature settings: the temperature our weather starts from, and how much moisture the ground gives the air, which feeds showers and thunderstorms downwind of wet country. We read it from the world's own climate map, a loaded region's and, elsewhere, the world's own climate layer, so a worldgen mod that lays out another climate moves our showers and storms with it: everywhere when it changes `GenMaps.climateGen`, and over the regions loaded at the time when it changes only their climate maps. A mod that changes the rain through `OnGetClimate` doesn't change where our showers grow.
- **The ocean map**: where the sea is ([The ocean map](The-Ocean-Map)).

A mod that sets the weather in vanilla's place doesn't reach our model. A wind pattern you set, or another mod's storm, changes what vanilla reports where it blows; our own wind, our storms and the waves they raise go on as our model has them, and so does what `ISeaWeather` answers. A precipitation override dries our rain, as it dries vanilla's, but leaves the wind and the sea as they were.

## Changing it

The weather a player meets is whatever the last hand to touch it left. Where we set the weather, we take our turn early, so a mod that adjusts the weather after us adjusts ours. Where we only add to vanilla, we go last, so we never stand between vanilla and a mod that adjusts vanilla.

- **`OverridePrecipitation`** (`/weather setprecip`) dries or soaks our weather as it does vanilla's. A mod that dries the world gets a dry world.
- **Event handlers.** Our `OnGetWindSpeed` and `OnGetClimate` handlers run after vanilla's and before those of vanilla's Devastation: our ModSystem's `ExecuteOrder` is 1. Handlers run in the order they are registered. We register the wind's in `Start` and the climate's in `StartServerSide` and `StartClientSide`; so a handler of yours adjusts our answer when it is registered in the same phase or a later one, from a ModSystem with a higher `ExecuteOrder`. An `OnGetClimate` handler registered in `Start` runs before ours, and we overwrite its rain.
- **Harmony.** A postfix of ours that sets a value runs first (`Priority.High`), so a postfix of yours at the default priority adjusts our value instead of being overwritten by it. These set the rain and the clouds:
  - `WeatherSystemBase.GetPrecipitation`, both overloads;
  - `WeatherDataReaderBase.LoadLerp`, the rain where no climate is loaded;
  - on a client, `WeatherDataReaderBase`'s `pgetBlendedCloudThicknessAt`, `pgetBlendedCloudOpaqueness`, `pgetBlendedCloudBrightness`, `pgetBlendedThinCloudModeness` and `pgetBlendedUndulatingCloudModeness`: each cloud tile vanilla draws, from our sky ([The look of the sea](The-Look-of-the-Sea));
  - on a client, `WeatherDataReaderBase.updateAdjacentAndBlendWeatherData`: the scene's and the fog's brightness under our cloud, and the fog's density from our fog and rain, in the weather's ambient at the player;
  - on a client, `CloudRenderer.CloudTick` and `CloudRendererMap.CloudTick`, which hold vanilla's own drift of the clouds at nothing: ours drift with the wind in our sky, the same for every player.

  Our sky stands only where our sea map reaches and while no `/weather setprecip` overrides the weather. A weather pattern's clouds and fog, vanilla's or another mod's, show only beyond our map.

  A postfix of ours on `ModTemperature.updateTemperature`, at the default priority, adds the difference between our season and vanilla's to the temperature it worked out. A postfix of yours that adds to the temperature there adds to ours, whichever runs first; one that sets it runs after both of ours at a priority below `Priority.Low`.

  Everything else of ours runs late (`Priority.Low`), after yours:
  - a second postfix on `ModTemperature.updateTemperature`, which adds the wind's warmth or cold;
  - a transpiler on `WeatherSimulationRegion.RandomWeatherEvent` ([Weather events](Weather-Events));
  - a postfix on `LoadLerp` that names the cloud tile the getters above answer for;
  - a prefix and postfix pair around `DefaultShaderUniforms.Update` and `EntityBoat.OnRenderFrame`, which read the wind's X as its strength: we hand them the vector's length for the call and put X back after. At the default priority, a prefix of yours on them runs before ours and sees the wind's X; a postfix of yours runs before ours and sees the length.

How each region's wind is set is on [Wind patterns](Wind-Patterns), and how weather events are picked on [Weather events](Weather-Events).
