Rough Seas needs to know where the sea is far beyond what is built: a wave grows over all the open water upwind, a current turns over a whole ocean, a hurricane grows only over warm sea and every low fills faster over land, the wind blows harder over the sea than over land, the air takes its warmth and moisture from the sea, and the sea softens the seasons of a coast. It asks the world. This page is for a mod that shapes the world's oceans, or calls vanilla's ocean layer.

## The world's own layer

Beyond what is built, Rough Seas reads the world's own ocean layer, `GenMaps.oceanGen`, the one worldgen builds the coast from. It never builds a second one, so the sea we compute lies where the world will build it. That layer checks each pixel against every point the world forces to be land, its spawn and its story places. A patch of ours on `MapLayerOceans.GenLayer` hands it, for the length of a call, only the points that fall in the region asked for, and the map stays the same to the pixel; a patch of yours there sees that shorter list.

The layer isn't thread-safe, and worldgen and Rough Seas both call it. So from the moment we first read it, we lock it: a prefix on its `GenLayer` takes a lock first and a finalizer releases it last. Your calls to it take the same lock, from any thread, and need nothing else from you. The world's climate layer, `GenMaps.climateGen`, and its landform layer, `GenMaps.landformsGen`, which we read the same way where nothing is built, are locked the same way, under one lock, since the two share one climate noise.

## A mod that reshapes the oceans

The layer gives numbers, not water, and which numbers mean sea depends on the world. We learn it from the built world: as players travel, we compare the layer with the columns around them, one every 32 blocks, salt water at sea level or land. Once we have seen 200 of each, we settle on the number that splits them best, and it never moves again. Until then we read the layer by a default of 128.

So a worldgen mod that reshapes the oceans needs nothing from us: the sea follows its map, as it does with [Terra Prety](Other-Mods#terra-prety). It should be there when the world is made, though: the world's save keeps what was learned, as `roughseas:oceancalibration`, and a mod added later meets a meaning settled without it. Leave that data alone.
