Rough Seas drives the game's own weather rather than replacing it, so most mods built for plain Vintage Story work beside it with nothing to do (see [For modders](For-Modders)). These are the mods we have tested it with, on Vintage Story 1.22.7: what changes when they share a mod set, and what we recommend. This page is for server owners and modders.

| Mod | Version | Verdict |
| --- | --- | --- |
| [Dynamic Seasonal Temperature](#dynamic-seasonal-temperature) | 1.4.0 | Compatible. |
| [Better and Improved Weather Continued](#better-and-improved-weather-continued) | 2.0.5 | Compatible: its cloud fixes no longer show. |
| [Realistic Water](#realistic-water) | 0.4.0 | Compatible. |
| [Realistic Rapids](#realistic-rapids) | 0.1.3 | Compatible. |
| [Extreme Weathers](#extreme-weathers) | 1.8.5 | Compatible, with changes on both sides. |
| [Terra Prety](#terra-prety) | 7.11.2-pre.1 | Compatible at world height 448. |
| [Wildcraft: Trees and Shrubs](#wildcraft-trees-and-shrubs) | 1.3.4 | Compatible: its woods build our vessels. |
| [SheyderMod](#sheydermod) | 2.1.1 | Compatible from Rough Seas 4.4.1. |
| [Shipworks+](#shipworks) | 1.1.0 | Works with issues: its ships don't ride our drawn swell. |
| [Shipwright](#shipwright) | 1.5.1 | Compatible: its boats are vessels of ours. |
| [Walkable Entities](#walkable-entities) | 1.0.44 | Compatible: a deck rides our swell with whoever stands on it. |
| [Player Model Library](#player-model-library) | 1.25.0 | Compatible from Rough Seas 5.0.1: its swim speed makes a stronger or weaker swimmer. |
| [Vanilla Varnished Planks](#vanilla-varnished-planks) | 1.0.6 | Compatible: its rafts, sailboats, seats and crude oars behave like vanilla's. |

Running Rough Seas with a mod not listed here? Tell us how it went on the [issue tracker](https://github.com/hoblin/rough-seas/issues).

## Dynamic Seasonal Temperature

[Dynamic Seasonal Temperature](https://mods.vintagestory.at/show/mod/69562) 1.4.0. Compatible: each mod works as it does alone.

Both mods add to the temperature vanilla works out, each in its own postfix on `ModTemperature.updateTemperature`. Rough Seas puts the sea's seasons in it, mild winters and cool summers on the sea and its coasts, and the warmth or cold its wind brings. Dynamic Seasonal Temperature lays its warm and cold spells on top, so a coast still has the milder season, and a cold snap still comes to it. Our storms read the sum, so a heat wave or a cold snap moves them as any temperature mod does.

## Better and Improved Weather Continued

[Better and Improved Weather Continued](https://mods.vintagestory.at/biwc) 2.0.5. Compatible: the rest of it works as it does alone.

Its fixes to vanilla's weather patterns' clouds no longer show: our sky sets every cloud tile out to the horizon, the light under the cloud and the fog.

## Realistic Water

[Realistic Water](https://mods.vintagestory.at/realisticwater) 0.4.0. Compatible: each mod works as it does alone.

## Realistic Rapids

[Realistic Rapids](https://mods.vintagestory.at/realisticrapids) 0.1.3. Compatible: each mod works as it does alone.

## Extreme Weathers

[Extreme Weathers](https://mods.vintagestory.at/show/mod/58501) rolls hurricanes, monsoons, blizzards, sandstorms, heat waves and cold snaps of its own, and each one covers the whole world at once. Rough Seas brings hurricanes, downpours and snow too, and ours travel across the map. In one mod set, Extreme Weathers stops rolling the storms that are ours and becomes how they look and what they do.

### Other versions

We tested Extreme Weathers **1.8.5**. Rough Seas reaches into Extreme Weathers' own code by the names of its settings, its tornado system and its event wind, so it works with any version that still has them. When one of them is gone, Rough Seas logs a warning naming it and leaves Extreme Weathers alone: both mods then roll their own storms side by side.

### Storms that are ours

Extreme Weathers' own hurricane, monsoon and blizzard rolls are off. Our [storms](Storms) bring the hurricane, the downpour and the snow instead. The change is made in memory when the server starts, so `extremeweather.json` in your `ModConfig` folder stays as you wrote it. `HurricanesEnabled` stays on, since it also switches Extreme Weathers' storm damage.

A server admin can see the settings as they stand with `/roughseas extremeweather`.

### What rides our weather

Most of Extreme Weathers reacts to the wind and rain where a player stands, not to its own events. Under our storms:

- **Damage.** Windows shatter and doors, thatch and leaves tear loose once our wind passes 1.3 (about 33 m/s: a hurricane's strongest wind).
- **Howl and shoving.** The wind howls, items blow away and animals get pushed, at the strengths Extreme Weathers sets.
- **Snow.** A cold storm of ours piles Extreme Weathers' deep snow.
- **Tornadoes.** Inside our hurricane, wherever its wind blows at nine tenths of a gale's strength or more, about 15 m/s, a tornado can come down. The roll happens every five minutes at Extreme Weathers' own `TornadoChance`. The tornado's world-wide storm sky is off: our hurricane's clouds are the weather's own.

All of it happens around the players inside the storm. A player far from it sees calm weather.

#### The wind cap

Extreme Weathers caps every wind at 1.05, which is below the 1.3 its own hurricane damage needs. Beside Rough Seas, the cap holds only while one of Extreme Weathers' own events runs, so our hurricane reaches that damage.

### What stays Extreme Weathers'

Sandstorms, heat waves and cold snaps still roll as Extreme Weathers decides. They act through levers the game itself has, and Rough Seas answers them as vanilla would:

- A sandstorm dries the world, our storms included: no rain falls under one.
- A heat wave or a cold snap shifts the temperature our lows read. A cold snap can silence a gale's thunder and a thunderstorm's [lightning](Lightning), since both need warm air. The showers and thunderstorms themselves grow on the air's own temperature and the day's warming, which neither moves.

Extreme Weathers' own weather patterns and events (`supercell`, `torrential`, `zephyr` and the rest) join the game's rotation as usual and play [by their own conditions](Weather-Events#they-fire-by-their-own-conditions). A pattern's clouds and fog no longer show: our sky draws them.

### A rare whiteout

Extreme Weathers' whiteout needs precipitation above 0.95 at −2 °C or colder, which our weather gives at about 7 mm an hour. Air at −2 °C carries little moisture, so the large weather's rain reaches that only where cold air rises hard. The core of a snow shower can, for the minutes it passes: a whiteout beside Rough Seas comes under snow squalls, as a real one does. A whiteout should come from real weather, not from a number raised for one mod.

## Terra Prety

[Terra Prety](https://mods.vintagestory.at/terraprety) 7.11.2-pre.1 redraws the world's continents and coasts. Rough Seas reads the world it builds as it is, with no code of its own for Terra Prety.

**Set world height 448** when you create the world, as Terra Prety's author recommends. How deep its seas are depends on the world height:

- At the default height of 256, Terra Prety's seas are only a few blocks deep, much of them marsh at sea level. Our storms raise only about a metre of sea there.
- From 320 up, vanilla's ocean floor returns. At 448 the open sea is about 90 to 96 blocks deep, with Terra Prety's shores, barrier islands and lagoons in front of it.

## Wildcraft: Trees and Shrubs

[Wildcraft: Trees and Shrubs](https://mods.vintagestory.at/wildcrafttree) 1.3.4 (it needs Herbarium) adds 44 woods. Beside Rough Seas, 43 of them build a [dugout](Dugout) and an [outrigger canoe](Outrigger-Canoe), the same way vanilla's woods do. Petrified wood builds none: it is stone in a tree's shape and doesn't float, and Wildcraft keeps it out of its own boats too.

### What its woods do in our vessels

- **Built** from the wood's own logs, as vanilla's are: a dugout burnt out of five of its logs lying on the shore ([How it is built](Dugout#how-it-is-built)), then rigged into an outrigger canoe with a float of three logs and poles split from three more ([How it is built](Outrigger-Canoe#how-it-is-built)), each of any wood. Its seven giant trees, whose logs come as sections, build from those sections as redwood does. Its woods split into laths for the frames of the [bark canoe](Birch-Bark-Canoe), the [coracle](Coracle) and the [hide currach](Hide-Currach), which take that wood's strength and weight.
- **Look.** A vessel wears its wood's own timber, taken from Wildcraft's log of that tree; an outrigger's float and poles wear theirs.
- **Named** after the wood of the hull, by the name Wildcraft gives it: an elm dugout, a mahogany outrigger canoe.
- **Mended** with that wood's own logs, as for a vanilla wood.
- **Weight** comes from the real tree's density, as for vanilla's woods. Six are heavier than seawater: azobe (ekki), guajacum (lignum vitae), leadwood, mangrove, umnini (pink ivory) and dalbergia (African blackwood). A dugout or outrigger of them floats while its side is above the water, but goes to the bottom when it floods ([Swamping](Surf-and-Swamping#swamping)); a dugout blank of them, solid wood, sinks the moment it is pushed in. A wood without a sourced density weighs as an unknown wood, 610 kg/m³.
- **Strength** comes from the real tree each wood stands for, by the same table as vanilla's woods ([Hull condition](Hull-Condition#what-it-is-made-of)):

| Wood | Real tree | MPa |
| --- | --- | --- |
| dalbergia | African blackwood | 214 |
| azobe | ekki | 196 |
| mangrove | red mangrove | 190 |
| leadwood | leadwood | 145 |
| umnini | pink ivory | 138 |
| jacaranda | Brazilian rosewood | 135 |
| eucalyptus | blue gum | 135 |
| ohia | ʻōhiʻa | 126 |
| guajacum | lignum vitae | 124 |
| tigerwood | goncalo alves | 117 |
| sapele | sapele | 111 |
| beech | European beech | 110 |
| ash | European ash | 104 |
| honeylocust | honey locust | 101 |
| yew | European yew | 97 |
| kauri | kauri | 87 |
| douglasfir | Douglas fir | 86 |
| linden | European lime | 85 |
| mahogany | big-leaf mahogany | 81 |
| sycamore | American sycamore | 69 |
| horsechestnut | horse chestnut | 68 |
| fir | silver fir | 66 |
| elm | English elm | 65 |
| catalpa | catalpa | 65 |
| poplar | black poplar | 64 |
| spruce | Norway spruce | 63 |
| willow | white willow | 56 |
| redcedar | western red cedar | 52 |
| tuja | northern white cedar | 45 |
| empresstree | paulownia | 38 |

The rest (cedar, which is Siberian pine, ginkgo, banyan, bearnut, tamanu, spurgetree, ghostgum, satinash, sal, bluemahoe, saxaul, charred and chlorociboria) have no published bending strength we could source, and count as an unknown wood: 93.5 MPa, the middle of the vanilla woods. Against a point blow or a cut, only beech, ash, linden, elm, spruce, willow and tuja of Wildcraft's woods have a measured toughness; the rest count as 60 kJ/m² ([What it is made of](Hull-Condition#what-it-is-made-of)). The server log names each unknown once.

### Canoes of elm and spruce bark

The [birch-bark canoe](Birch-Bark-Canoe) is built of the barks real canoes were made of: birch, elm and spruce. Wildcraft has elm and spruce, so a knife strips their standing trunks of at least five blocks into an elm-bark or a spruce-bark canoe, and the trunk stands on bare, in Wildcraft's own debarked wood, and still fells whole. Their logs give bark for patches with a knife, mended with the same bark. Its other barks build no canoe. Any of its 43 woods splits into poles and laths for a canoe's frame, which then has that wood's strength and weight.

### Its own boats

Wildcraft's raft and sailboat stay as Wildcraft made them. Rough Seas' hull condition, mending and sea forces don't reach them.

### For server owners and modders

- Vessels of Wildcraft's woods carry its name in their codes, `roughseas:dugout-wildcrafttree-elm`, so two mods with a wood of the same name never meet. Vanilla's woods keep their codes, `roughseas:dugout-oak`.
- Take Wildcraft out of a world and the vessels built of its woods go with it, as its own blocks do.
- Any other mod's trees work the same way, with nothing to write for it. Rough Seas reads every mod's `worldproperties/block/wood.json`, and builds from the blocks a wood has in vanilla's shapes: `log-placed-{wood}-ud` and `-we`, `plank-{wood}`, `debarkedlog-{wood}-ud` and `logsection-placed-{wood}-ne-ud`, in that mod's own domain. A mod's birch, elm or spruce gives canoe bark: its standing trunk, `log-grown-{wood}-ud`, strips into a canoe and becomes our `roughseas:debarkedtrunk-{wood}`, with that log's tree-felling group and leaf hold and that wood's debarked texture, dropping the mod's `debarkedlog-{wood}-ud`. Poles come as `roughseas:pole-{domain}-{wood}-{length}` and laths as `roughseas:lath-{domain}-{wood}-{length}-{dry|wet}`.

## SheyderMod

[SheyderMod](https://mods.vintagestory.at/sheydermod) 2.1.1 is a client-side shader pack: specular highlights, deferred lighting, bloom, fog, its own water. Beside Rough Seas 4.4.1 or later, each mod works as it does alone: our waves, foam and wet sand ride under SheyderMod's water and lighting. Rough Seas 4.4.0 broke SheyderMod's terrain shader with its wet sand; use 4.4.1.

### For modders

- Rough Seas draws its waves from a texture of the sea around the player, read in vanilla's shared `vertexwarp.vsh`. That texture sits on the highest texture unit the graphics card offers, the eight textures of the seabed the surf reads on the eight units below it, and all are kept out of the engine's numbering of samplers, so every vanilla sampler stays on the unit vanilla gives it, in every shader program. A mod that binds its own texture to a fixed unit, as SheyderMod binds its specular map to unit 7, can count on vanilla's numbering.
- The client command `.surface samplers` lists each shader program's samplers by unit as the engine numbers them, and where our wave texture is read.
- SheyderMod replaces `chunkopaque.fsh` and `chunktopsoil.fsh` too, and shades terrain outside `main` in a function of its own. Our wet sand darkens the ground there as well: its code goes at the top of the shader, not before `main` ([Beside a shader mod](For-Modders#beside-a-shader-mod)).
- Rough Seas tessellates vanilla's water near the player: `chunkliquid` and `chunkliquiddepth` gain tessellation stages, and the liquid mesh pools draw `Patches`. SheyderMod replaces only `chunkliquid.fsh` among the water's shaders and draws no liquid pool itself, so nothing changes for it. A mod that draws the liquid pools with its own program must do so with tessellation stages, or draw nothing there. SheyderMod's reflections read `liquidDepth` as a flat surface and don't follow the finer shape.

## Shipworks+

[Shipworks+](https://mods.vintagestory.at/show/mod/74534) 1.1.0 builds walkable ships of seven hulls, from a sloop to a man o' war, and three small boats: a dinghy, a canoe and a kayak. It needs [Walkable Entities](https://mods.vintagestory.at/walkableentities) (we tested 1.0.33). It made itself compatible with Rough Seas: with both in a mod set, its ships sail in our wind and feel our sea. Beside Rough Seas 2.0.1 it works with one issue: its ships don't rise and roll with our drawn swell.

### Its ships

- **Wind and sea.** They sail by our wind's direction and strength, and the helm shows our Beaufort force, wave height and current.
- **Their own rules.** Shipworks+ takes our wave height and current and applies them by its own model: head seas slow a ship, waves come aboard over a low freeboard and through open gun ports, a flooded ship founders, and the current sets it off course. Our [surf and swamping](Surf-and-Swamping), [bailing](Bailing), [hull condition](Hull-Condition) and [mooring](Mooring) don't reach them; its own wear, pumps and anchors do that work.
- **Level on the swell.** Beside Rough Seas 2.0, its ships lie level on the swell we draw and don't lift, roll or pitch with it; the client log says `[shipworks+] Rough Seas is installed but its drawn waves could not be read`. In a 2.4 m sea a sloop held level while its dinghy beside it rolled 15°. Its hulls don't take our pose: they override vanilla's boat rendering. We now publish [the drawn sea](Reading-the-Sea#the-drawn-sea), the pose our own vessels take, for its ships to ride once Shipworks+ reads it there.

### Its small boats

The dinghy, the canoe and the kayak carry our [sea forces](Building-a-Vessel#taking-the-sea), [bilge](Building-a-Vessel#the-bilge), [mooring](Building-a-Vessel#mooring) and [drift](Building-a-Vessel#currents). They ride our swell, sway with the water under it (read at the surface, as they float by no draft of ours), ship water and are bailed like ours, drift with the current when left alone, and tie to a stake. They carry no hull of ours, so our sea doesn't crack or break them, and they take no anchor. Our wind doesn't push them: they carry no `roughseas:windage`. Nor do they float by our mass: each keeps the fixed freeboard Shipworks+ gives it, settles by its bilge's fill, and lies awash when swamped but never sinks. Their speed follows everything aboard as ours does, from their own weight with one rider: a second rider, armour, containers and water aboard each slow them.

The boats a ship carries on its davits are vanilla's sailboat, ours in every way: they float by their mass, ship water, crack, flood, sink and anchor like any sailboat, and keep their hull while hoisted aboard. Beside [Walkable Entities](#walkable-entities) 1.0.44, a player standing on one rides our swell with its deck, as on any sailboat. The ships' own decks are Shipworks+'s, which our change to Walkable Entities doesn't reach: they stay level as the ships do.

### For server owners and modders

- With Rough Seas in the set, Shipworks+ leaves damage to vanilla's raft and sailboat to our [hull condition](Hull-Condition#weapons-explosions-and-lightning): its cannonballs strike their hulls through ours.
- Shipworks+ floods its ships by our wave height whatever our [world settings](World-Settings#the-mechanics) are. Its own `Sinking` setting, in `shipworksplus.json` in the `ModConfig` folder, decides whether a flooded ship founders.
- Shipworks+ carries its own fix for players who see the swell's crests in different places: it sets our wave clock to the world's. It never starts beside Rough Seas 2.0 and later, because it stops at the same failed read of our drawn waves, and it is no longer needed: our waves run on the world's clock, the same on every client, which a mod reads as `IDrawnSea.Seconds` ([the drawn sea](Reading-the-Sea#the-drawn-sea)).
- `RoughSeas: false` in that file stops its ships reading our sea. The small boats keep our behaviours: they get them by patch whenever Rough Seas is installed.

## Shipwright

[Shipwright: Vessels of Distant Shores](https://mods.vintagestory.at/shipwright) 1.5.1 adds ten boats: a catboat, a coracle, a drakkar, a faering, a kayak, a large junk, a punt and three reed boats (the totora, the reed longboat and the sailed reed boat). Beside Rough Seas they are vessels of ours: each rides our [drawn swell](Storms), takes the [sea](Surf-and-Swamping), the [current](Currents) and the wind, ships water and is [bailed](Bailing), cracks and floods by its [hull condition](Hull-Condition), and ties to a stake with our [mooring](Mooring).

### Other versions

We tested Shipwright **1.5.1**. Rough Seas reaches into Shipwright's boat class by name, so it works with any version whose boat class still has the members vanilla's boat has. When one of them is gone, Rough Seas logs a warning naming it and leaves Shipwright's boats as Shipwright made them.

### Its boats in our sea

- **Measured from its models.** Each boat's hull, depth, hold and the side the wind meets are measured from Shipwright's own shapes, as ours are.
- **Weighed as real craft.** Shipwright gives most of its boats 120 or 1200 kg whatever their size. Ours weigh what a real craft of that size and build weighs: the drakkar 6 t, as the Sea Stallion of Glendalough scaled to its size; the catboat 770 kg and the faering about a tonne, as Kraka Fyr; the punt 240 kg, as a Cambridge punt; the coracle 73 kg and the kayak 23 kg, by their skins. The reed boats weigh their bundles of reed, measured from the model. Each weight, and every other number, carries its source in our patch.
- **Built of what they are.** The planked boats crack plank by plank and are mended with planks of their wood. The coracle and the kayak are hide over a frame, mended with a large prepared hide. The reed boats soak up water and dry out as [our reed boat](Reed-Boat) does, and can't be mended.
- **Their own sails and paddles.** They row, paddle and sail as Shipwright makes them. Our rowing reaches only our own vessels and vanilla's raft, and our sails only ours and vanilla's sailboat.
- **Blown by our wind.** The wind pushes each boat by what stands above its water, hull and rig, as it pushes ours: sideways as it goes and downwind when left alone. A sail set on one of them doesn't catch our wind; Shipwright drives it.
- **Picked up whole.** A boat Shipwright lets you pick up keeps its cracks in your hands, and they are there when you set it down again.

### For server owners and modders

- Our behaviours reach Shipwright's boats by a JSON patch, `patches/compat-shipwright.json`, which applies only while Shipwright is installed and its boat class has what we reach.
- Take Shipwright out of a world and its boats go with it, as its own blocks do. Rough Seas needs nothing else.

## Walkable Entities

[Walkable Entities](https://mods.vintagestory.at/walkableentities) 1.0.44 lets a player stand and walk on a moving boat's deck: vanilla's raft and sailboat, and the boats of mods it supports, Shipwright's among them. Our vessels can't be walked on.

### Other versions

We tested Walkable Entities **1.0.44**. Rough Seas reaches into Walkable Entities' code by name (the pose of a boat's deck and the deck a player stands on), so it works with any version that still has them. When one of them is gone, Rough Seas logs a warning naming it and leaves Walkable Entities alone: a player standing on a deck then stays level while the boat rises and rolls with our swell around them.

### Standing on a deck at sea

- **The deck rides the swell.** On a boat we pose on our drawn swell, the deck Walkable Entities carries a player on rises, falls, rolls and pitches as the boat is drawn, and the player and the camera with it.
- **The server sees the level deck.** Our swell is drawn on each client; the server keeps the boat on still water. A player standing on a deck sends the server their place on the level deck, as a rider in a seat does, so the server never takes them for someone overboard in a trough.

### For server owners and modders

- Only boats with our `roughseas:seaforces` change. Walkable Entities carries a player on any other boat exactly as it does without us.
- [Shipworks+](#shipworks) needs Walkable Entities too. Its ships keep their own walkable decks, which this change doesn't reach.

## Player Model Library

[Player Model Library](https://mods.vintagestory.at/playermodellib) 1.25.0 lets other mods give the player a body of their own, such as the Female Seraph, and gives a character a swim speed that a body, class or trait can raise or lower.

With [realistic swimming](Swimming) on, Rough Seas strokes the swimmer by its own arms, and a character's swim speed multiplies how hard they pull, as the game's walk speed and the [Swimming strength](World-Settings#swimming-strength) setting do: a swim speed of 1.5 pulls half as hard again, up to 10 times. A character with no swim speed of its own swims as everyone else does. A character Player Model Library makes unable to swim sinks to the bottom and walks along it, with realistic swimming on or off. With realistic swimming off, swimming is the game's own, and Player Model Library's swim speed works as it does without Rough Seas. Rough Seas 5.0.0 left a swimmer hanging in the water beside it, with realistic swimming on; use 5.0.1.

## Vanilla Varnished Planks

[Vanilla Varnished Planks](https://mods.vintagestory.at/vanillavarnished) 1.0.6 adds ten treated wood finishes (`varnished-oak`, `varnished-pine`, `varnished-ebony`, `varnished-purpleheart`, `varnished-acacia`, `oxidized-maple`, `bleached-walnut`, `washed-redwood`, `sanded-ebony`, `varnished-baldcypress`) with their own rafts, sailboats, boat seats and crude oars in the `vanillavarnished` domain, reusing vanilla's boat shapes.

Beside Rough Seas, those boats and tools receive the same patches as vanilla's:

- **Rafts and sailboats.** Both get our [hull condition](Hull-Condition), [sea forces](Surf-and-Swamping), [bilge](Bailing) (sailboats), [mooring](Mooring), [drift](Currents), [windage](Wind-and-Waves), [propulsion](Paddles-Poles-and-Oars) (rafts) and wind-driven [sails](Sailboat) (sailboats), plus `ItemVessel` durability when picked up. Each variant uses its base vanilla wood's density, strength and toughness, repairs with its own planks (sailboats) or flax twine (rafts), and breaks into its own planks, support beams or debarked logs.
- **Seats and oars.** Seat configs on its sailboats, rafts and attachable boat seats are updated from pre-1.22 `mountOffset` to 1.22 `riderOffset` with `HullAP` boarding, and its crude oars act as 2 m poles like vanilla's crude oar.

### For server owners and modders

- Compatibility lives in `patches/compat-vanillavarnished.json`, gated by `dependsOn: [{ "modid": "vanillavarnished" }]`, with no C# hooks. Removing Vanilla Varnished Planks removes its boats cleanly without affecting Rough Seas.
