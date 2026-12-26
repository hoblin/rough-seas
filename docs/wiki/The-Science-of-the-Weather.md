What Rough Seas' wind, rain and storms stand on, and where we bent it. The waves they raise are on [The science of the waves](The-Science-of-the-Waves).

## The world's scale

- **Space.** Vintage Story draws the world small: 50,000 blocks from pole to equator, about 200 times less than the Earth's 10,000 km, and its climate zones are squeezed to fit (the world setting `polarEquatorDistance`). Rough Seas reads the same squeeze: a block across the world is 200 m of real distance in a default world, and 100 m in the *Rough Seas* playstyle, which sets 100,000 blocks from pole to equator. Storm sizes, speeds and birth rates are real distances and areas, turned into blocks by the world's own scale. Heights and depths are not squeezed: a block is a metre.
- **Time.** A day in the game is a day: storms live, travel and blow for as many days as real ones. Only the calendar is short, 12 months of 9 days. So the seasons follow the game's calendar, about 3.4 times faster than the real year, while each day's weather is a real day's.

## Temperature and the seasons

- **The yearly mean** of a place is the one worldgen gave it, so a place keeps the climate its forest or desert grew in. Only the swing of the seasons around it is ours.
- **Land** swings as vanilla's climate has it: 65 °C from coldest to warmest month times the latitude's share of the way to the pole, coldest in mid-January, 25 days after the shortest day, near the 29 days measured over land (Stine and others, below).
- **Sea** answers the sun more slowly than land, since its heat goes deep. Its seasons swing 28 °C for each kW m⁻² of the sun's yearly swing and follow the sun by 56 days, where land on average swings 74 °C and follows it by 29 (CRU records north of the tropics, 1954–2007; [Stine, Huybers and Fung 2009](https://phuybers.sites.fas.harvard.edu/Doc/Stine_Nature2009.pdf)). The sun's yearly swing at each latitude comes from its daily light over the year. So at 50° the sea swings 12 °C from coldest to warmest month; the air at Plymouth, on the coast, swings 10. The sea is coldest in mid-February and warmest in mid-August. The water's own temperature is that, plus a current's warmth, and never below −1.8 °C, where sea water freezes. The game's sea never freezes, so it stays open in any frost. The air over it keeps its own season round its yearly mean: the warmth open water gives the air in a frost is the weather's to add.
- **A coast** lies between the two, as Stine and his co-authors found every place does: its seasons are a mixture of the land's and the sea's. On the static map a place mixes them by its own share of sea, so a coast's mildness reaches about a cell inland, 100 km. Sea air carried further on the wind is the weather's to add.

## Wind

- **The Beaufort scale**, as the World Meteorological Organization keeps it, names the wind's strength everywhere in the mod. ([Beaufort scale](https://en.wikipedia.org/wiki/Beaufort_scale))
- **Background wind.** About 7 m/s over the open sea and 2–4 m/s over land are the means reanalyses and ship records give. Out of storms the wind averages 7 m/s at sea and 4 m/s ashore. ([Copernicus wind climatology](https://data.marine.copernicus.eu/product/WIND_GLO_PHY_CLIMATE_L4_MY_012_003))
- **Prevailing winds** follow the Earth's circulation by latitude: the trade winds, the westerlies and the polar easterlies.

## Rain

- **How often.** Showers fall on as large a share of the hours as satellites measure for all rain in the climate: under 4 percent in deserts, about 10 percent in most places, over 30 percent in the tropical rain belts (hourly CMORPH; [Trenberth and Zhang 2018](https://www.osti.gov/biblio/1541808)). The climate is the world's own, as worldgen laid it out: a desert ends where the game's cacti stop growing, at a rainfall of 0.25, and a rainforest starts where its kapok and tree ferns grow, at 0.73. Between them the share follows the place's rainfall. Storms bring their own rain on top of that share, up to about four hours in a hundred more where depressions are common, so a middling climate in the storm tracks rains about 14 percent of the hours against the measured 10.
- **How long.** A shower stays over one place for about two hours. Hourly records give 1.5 to over 3 hours.

## Gales: mid-latitude depressions

- **How many.** About 440 depressions cross the North Atlantic each year, 130 of them in winter (ERA5 reanalysis, 1979–2020; [Lodise et al. 2022](https://cdip.ucsd.edu/themes/media/docs/publications/journal_articles/JGROceans_Lodise.pdf), Table 1). Over the basin that is about one new depression per million km² a month in winter; ours are born at the same rate per day and area.
- **Where and when.** They follow the storm tracks, between 30° and 70° of latitude and densest near 50° ([Hoskins and Hodges 2002](https://doi.org/10.1175/1520-0469(2002)059%3C1041:NPOTNH%3E2.0.CO;2)). Spring brings 0.87 of winter's number, summer 0.65 and autumn 0.88 (Lodise et al.).
- **How strong.** Most peak near 21 m/s, and 3 to 5 percent reach hurricane force (QuikSCAT; [von Ahn et al. 2006](https://ocean.weather.gov/quikscat/WAF_VonAhn_Sienkiewicz.pdf)). A depression grows on the temperature difference between cold polar and warm subtropical air, which meteorologists call baroclinity. So its strength follows the north-south temperature gradient where it is born, as the game itself computes it with every mod that changes temperature. Winter's gradient is about twice summer's, and winter's gales come about eight times as often as summer's, within the five to ten times the real North Atlantic shows.
- **Shape.** Its strongest winds blow in a broad band 110 to 330 km from its centre (NOAA Ocean Prediction Center composites, [Mariners Weather Log 2005](https://vos.noaa.gov/MWL/april_05/cyclones.shtml)), and fade only toward its edge. Its edge lies 400 to 800 km from the centre: 300 to 500 km over the Mediterranean ([Schneidereit et al. 2010](https://mi-pub.cen.uni-hamburg.de/static_pages/fraedrich/fileadmin/files/forschung/theomet/docs/pdf/2010-Schneidereit-Ble-Frae-QJ.pdf)), over 900 km over the oceans (Rudeva and Gulev).
- **Life.** It moves at 15 to 55 km/h (Lodise et al.) and lives 2 to 5 days. It peaks near the middle of its life, deepening fastest in its last day before the peak, then slowly fills ([ERA5 composites, WCD 2021](https://wcd.copernicus.org/articles/2/1111/2021/); [WCD 2026](https://wcd.copernicus.org/articles/7/873/2026/)).

## Hurricanes

- **How many and where.** 6.4 Atlantic hurricanes a year ([NOAA AOML](https://www.aoml.noaa.gov/hrd/tcfaq/E10.html), 1981–2016), born at least 5° from the equator and mostly between 10° and 20°, over water of at least 26.5 °C ([NOAA AOML](https://www.aoml.noaa.gov/hrd/tcfaq/A15.html); Gray 1968), from June to November, peaking in September ([NHC climatology](https://www.nhc.noaa.gov/climo/)).
- **Shape.** The strongest wind rings a small eye, and gales reach three to six times further out ([Chavas and Emanuel 2010](https://dspace.mit.edu/handle/1721.1/64407)).
- **Life.** They move at 17 to 50 km/h, faster toward the poles ([NOAA AOML, HURDAT](https://www.aoml.noaa.gov/hrd/tcfaq/G16.html)). Real ones live 4 to 7 days, a week or more for the long-lived; ours live 3 to 7.

## Squalls

Squall lines move at 30 to 80 km/h; the Amazon's coastal lines run at 50 to 60 km/h and come every two days. How often squalls form at sea is not yet taken from measurements: there are few marine statistics of them, so their rate stays the one the mod started with.

## Where we bent reality, and what is not yet real

- **The world's scale** (×200 across, a block a metre high) and **the short calendar** are the game's own; we follow them. The sea's lag is a share of the year, so it follows the short calendar too.
- **Sea air reaches no further inland than a coast's own cell.** Real sea air comes on the prevailing wind and keeps a west coast in the westerlies mild for a thousand kilometres; ours waits for the weather's own winds to carry it. Until then the middle of a large island has the land's seasons.
- **Open water doesn't yet warm the air in a frost.** The game's sea never freezes, and real open water keeps the air over it far milder in a polar winter than ice or land would; ours keeps the sea's own season round the place's yearly mean, as cold as worldgen laid it down, until the weather carries the water's warmth into the air.
- **Winter gales come too seldom.** At 47° north our open sea sees gale-force wind under 2 percent of a winter; the North Sea, among the stormiest seas, sees 7 to 14 percent. The births, seasons and strengths above come from measurements; how wide a depression's gale-force band is, and how long it blows at one place, are not yet measured for the mod.
- **Squalls' frequency** is the mod's own, not yet from data.
- **Rain in the storm tracks comes too often.** Showers alone rain the measured share of hours, and storms rain on top of it, so where depressions pass often it rains up to about four hours in a hundred more than measured.
