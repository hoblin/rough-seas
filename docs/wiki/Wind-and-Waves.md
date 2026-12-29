The sea has weather of its own. Wind has a direction and a strength, it changes over hours as lows and highs pass, and the waves follow it. Every vessel feels the waves; trees, clouds, rain and the roll of a boat all follow the wind, so a look around tells you what the sea is doing.

## Wind

The wind blows from high pressure to low, turned aside by the world's spin: to the right north of the equator, to the left south of it. One field of pressure lies over the whole world, and every wind you meet comes from it, but for the short squall that rushes out ahead of a [thunderstorm's rain](Storms#showers-thunderstorms-and-squalls):

- **The belts.** They follow from the world's own climate, from how much colder the poles are than the equator. Near the equator lies the Hadley cell, about 25° to 30° wide in a world of the game's own climate, and inside it the trade winds blow from the east. Near its edge lie belts of high pressure, where the wind is light and the air dry. Poleward of it the westerlies blow, driven by the depressions that cross there. The game's world cools evenly all the way to its poles, so its westerlies reach the poles: there are no polar easterlies.
- **The land.** A wide land builds high pressure over itself in winter, when it is colder than the sea, and low pressure in summer, when it is warmer. A small island is too small to build either.
- **Lows and highs.** Depressions and highs drift across the world for days, and each turns the wind around itself ([Storms](Storms)). Between them the wind backs, veers, freshens and drops.

Over land the wind blows weaker than over the sea, and crosses the isobars toward the low at a steeper angle, since the ground drags on it harder.

| Midsummer | Midwinter |
| --- | --- |
| ![Sea-level pressure over 8000 km around the spawn of a world in midsummer: low pressure in red to the north, high pressure in blue to the south, isobars every 4 hPa, coasts in black, and white arrows showing the wind, which blows from the west across the middle](images/weather/pressure-summer.png) | ![The same area in midwinter: the pressure falls more steeply from south to north, deep lows lie in the north, westerly winds blow across the north, and the trade winds blow from the east across the south](images/weather/pressure-winter.png) |

The maps show the pressure at sea level, from 970 hPa in red to 1040 in blue, north at the top. Winter's colder poles steepen the fall of pressure from the equator to the pole, so its westerlies blow harder and its lows run deeper.

The lows and highs travel with the wind about 3 km up, which in the westerlies blows from the west, so the sky to the west is where your weather comes from there.

Trees sway with the wind's strength. Their sway does not show its direction, because the game's foliage only bends one way; read the direction from the clouds, or from the coordinates readout: with the game's coordinates shown, a second line gives the wind where you stand, such as `WSW 6 Bft · 11 m/s`, where it blows from, its [force](#the-beaufort-scale) and its speed, in your own language.
The wind pushes every vessel downwind, a light one with high sides the most: left alone, it drifts with the wind as well as the [current](Currents), and under way it is pushed a little sideways. A sail on the [outrigger](Outrigger-Canoe#sailing-it) or the [sailboat](Sailboat#sailing-it) drives you by it ([how](The-Science-of-the-Hull#under-sail)).

![An outrigger canoe under a crab-claw sail in a moderate breeze: on a beam reach, shunting, sailing back the way it came, bearing away and coming up again](images/outrigger-canoe/sailing.webp)

## The Beaufort scale

The [Beaufort scale](https://en.wikipedia.org/wiki/Beaufort_scale) is how sailors have named a wind's strength since 1805. Rough Seas speaks it everywhere: the coordinates readout, the storms, the whitecaps.

| Force | Wind, m/s | Name |
| --- | --- | --- |
| 0 | under 0.3 | calm |
| 1 | 0.3 | light air |
| 2 | 1.6 | light breeze |
| 3 | 3.4 | gentle breeze |
| 4 | 5.5 | moderate breeze |
| 5 | 8.0 | fresh breeze |
| 6 | 10.8 | strong breeze |
| 7 | 13.9 | near gale |
| 8 | 17.2 | gale |
| 9 | 20.8 | strong gale |
| 10 | 24.5 | storm |
| 11 | 28.5 | violent storm |
| 12 | 32.7 | hurricane |

## Waves

A wind raises waves by blowing across water, and how high they grow depends on three things: how hard it blows, how far it blows over open water, and for how long. Rough Seas grows them the way coastal engineers predict waves, from exactly these; the models are on [The science of the waves](The-Science-of-the-Waves). The water decides as much as the wind.

- **The fetch.** The fetch is the stretch of open water the wind has blown across before it reaches you, measured straight upwind to the shore. A pond barely ripples in a gale that raises a heavy sea in open water.
- **The depth.** Shallow water holds the waves down and shortens them, so the same wind raises less in a shallow bay than offshore.
- **The time.** Waves take hours to build, and days to build fully. The sea answers to the wind of the last half hour to three days, whichever raises it highest. A wind that has just risen raises a short, choppy sea, and a gale that has blown all day a long, high one.

![The fetch is the open water upwind of you, measured straight to the shore; over the shallows the waves stay low, over deep water they grow with the fetch](images/diagrams/fetch.svg)

### The world's scale

The world is drawn smaller across than the Earth, so a block of fetch counts as more than a metre of real water: 200 m in a default world, 100 m in the *Rough Seas* playstyle, which spreads the climate zones twice as wide. In a default world a lake 500 blocks across raises the sea of a real 100 km lake. Heights and depths are not squeezed: a block is a metre.

### How high

The sea in a steady wind, from the formula, by force (height, then the time between waves):

| Force | Pond, 100 blocks across, 3 m deep | Lake, 500 blocks, 10 m deep | Bay, 5000 blocks, 30 m deep | Open sea, a day of wind | Open sea, three days |
| --- | --- | --- | --- | --- | --- |
| 3 | 0.2 m, 2 s | 0.4 m, 3 s | 0.5 m, 3 s | 0.5 m, 3 s | 0.5 m, 3 s |
| 4 | 0.4 m, 3 s | 0.7 m, 4 s | 1.1 m, 5 s | 1 m, 5 s | 1.1 m, 5 s |
| 5 | 0.5 m, 3 s | 1 m, 5 s | 1.9 m, 7 s | 1.8 m, 6 s | 2.2 m, 7 s |
| 6 | 0.6 m, 3 s | 1.3 m, 5 s | 2.6 m, 8 s | 2.7 m, 8 s | 3.6 m, 9 s |
| 7 | 0.7 m, 4 s | 1.6 m, 6 s | 3.3 m, 8 s | 3.8 m, 9 s | 5.6 m, 12 s |
| 8 | 0.9 m, 4 s | 1.9 m, 6 s | 4 m, 9 s | 5.1 m, 10 s | 7.9 m, 14 s |
| 10 | 1.1 m, 4 s | 2.4 m, 6 s | 5.2 m, 10 s | 8 m, 13 s | 12.5 m, 17 s |
| 12 | 1.4 m, 4 s | 3 m, 7 s | 6.3 m, 10 s | 11.4 m, 15 s | 15 m, 20 s |

A day of wind over open water raises the sea the Beaufort scale describes for each force, the sea sailors see on an ordinary crossing. Three days of the same wind raise a fully developed sea, higher still, as in the longest real storms. It rarely comes to that: the wind seldom holds that long.

And how a sea builds in a 20 m/s wind over open water: 0.6 m after an hour, 1.6 m after four, 4.3 m after sixteen, 5.5 m after a day and 8.6 m after three. When the wind drops the sea does not: the waves the last hours built keep running.

The highest seas bend down softly above 9 m and never pass 16 m. The formula alone would give a hurricane waves of 30 m and more, half the height of the world, which no real sea reaches and no ship would survive.

## Every wave is different

The height in these tables is the *significant height*: what an observer reports, the average of the highest third of the waves. Real waves scatter around it, and Rough Seas draws each one from the same distribution oceanographers use. Most waves are lower than the significant height. About one in a hundred is half again as high, and one in three thousand twice as high. That one is what breaks over a boat that rode out a hundred smaller ones.

![How many waves reach each height: most are lower than the sea's height, one in a hundred half again as high, one in three thousand twice as high](images/diagrams/wave-heights.svg)

## What a wave does

Each [vessel](Vessels) meets them in its own way: a low [dugout](Dugout) ships water in a 2 m sea that a [currach](Hide-Currach) rides over. What happens when a wave reaches a vessel is on its own page, [Surf and swamping](Surf-and-Swamping): the water it ships, and the breaker that strikes the hull. Waves also strain a [mooring](Mooring) and drag an [anchor](Anchoring).

You see the waves as high as they are: the swell and its whitecaps are drawn from this same sea, cell by cell around you, and boats ride it. How it looks, and how it was tuned against photographs of the real sea, is on [The look of the sea](The-Look-of-the-Sea).
