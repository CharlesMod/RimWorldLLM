# Mechanics cards for the lookup tool. Each card starts with "## name | alias, alias" and is a few plain statements of how the
# game works and, for the cards moved from the strategy, their counters: no hidden map facts, nothing about future events. Lines starting with # outside a card are comments.

## stockpile | stockpiles, stockpile zone, storage, stored, shelf, shelves
A stockpile is a zone where colonists who can haul put items. Only items in a stockpile or on a shelf count as stored: the resource numbers and the food days in storage come from storage. Make one with zone kind stockpile; a preset says what it takes, and its priority says which stockpile fills first. Items left on the ground outside storage are not stored, and outdoors under the sky they deteriorate.

## hauling rules | haul, hauling items, how hauling works
Hauling moves items into storage. Only colonists with Hauling on (and not incapable of it) do it, and only into a stockpile or shelf that accepts the item and has room: with no stockpile, nothing is hauled. Builders and haulers both carry materials to blueprints.

## trade | trading, traders, trader, silver, selling, buying
A trader can take items that are stored or lie inside the home area, and that a colonist can reach; silver lying elsewhere cannot be spent. Trade needs a trader who is here (a caravan, a ship by comms console, or a settlement) and a colonist who can talk to negotiate; prices depend on that colonist's Social skill. A trade cannot be undone.

## forbidden | forbid, forbidden items, allow, allowed
A forbidden item is ignored by everyone: it is not hauled, eaten, sold, used or built with until it is allowed. Items dropped by raiders and visitors, and drop pod contents, often arrive forbidden.

## home area | home, home zone
The home area is where colonists put out fires, clean and repair. Items inside it can be traded even when not stored. By default new buildings extend it.

## roof | roofs, shelter, roofed, sky
A roof keeps rain and snow off, stops stored items from deteriorating outdoors, and with walls lets a room hold its temperature. Roofs are built over enclosed rooms within reach of a wall or column (about 6 cells). Overhead mountain cannot be removed.

## meals | meal, cooking chain, kitchen, cooking meals
Meals are cooked at a campfire or a stove from raw meat or plants, by a colonist with Cooking on, through a bill on that bench (for example cook simple meal, or do until there are N). A simple meal needs about 0.5 nutrition of raw food and feeds a colonist once; a fine meal needs both meat and plants and a better cook. Colonists eat raw food when there is nothing else, and dislike it.

## blueprint | blueprints, construction, frame, building waits, why a blueprint waits
A blueprint is built only when a colonist with Construction on and enough skill for it is free, the materials exist, are allowed and can be reached, and the cells are clear. Materials are carried to it first, then it becomes a frame and is built. Inspecting a blueprint that waits shows what it lacks.

## food poisoning | poisoning, sick from food
Food poisoning comes from meals cooked in a dirty room or by a cook with low Cooking skill, and from eating rotten food. A clean kitchen (a floor, cleaning) and a better cook make it rarer.

## temperature | heat, cold, heater, cooler, hypothermia, heatstroke
Colonists get hypothermia or heatstroke outside their comfortable range, faster with poor clothes. Heaters and coolers move a closed room toward the target they are set to; a room open to the outside loses its temperature.

## freezer | rot, rotting, food rots, spoil, spoilage
Food rots over days at room temperature and does not rot when frozen (below 0 C). A freezer is a closed, roofed room with a cooler blowing its cold side in, set below 0 C. Rotten food causes food poisoning.

## mood | happiness, thoughts, mental break, break, breaks
A colonist's mood is the sum of their thoughts: food, rooms, sleep, comfort, recreation, pain, deaths, and how others treat them. Under the break thresholds (minor, major, extreme; traits move them) a colonist may have a mental break: sulk, binge, hide, wander, or turn violent. Fixing what their thoughts complain about raises mood.

## medicine | tending, tend, doctor, wounds, illness, sick
Wounds and illnesses are tended by colonists with Doctor on. A person is tended only in a bed (a sleeping spot counts); a clean room helps. Medicine raises tend quality (herbal, then industrial, then glitterworld); the medical policy says what may be used. Bleeding wounds left untended can kill; an illness is a race between immunity and the illness.

## prisoners | prisoner, recruit, recruiting, captives, warden
Captured people are kept in a room with a bed marked for prisoners. Colonists with Warden on feed them and talk to them: talks first lower resistance, then recruiting can succeed. Some prisoners can never be recruited. Unhappy prisoners may try to escape.

## taming | tame, animals, handling, training
Taming is done by a colonist with Handling on and enough Animals skill; the animal's wildness sets how hard it is, and some animals need food to be offered. A failed attempt can make some animals attack. Tamed animals need food and can be trained by handlers.

## fire | fires, burning, firefighting
Fire spreads through flammable floors, walls, plants and items. Colonists with Firefighting on put out fires inside the home area; rain puts fires out. Wood burns; stone and steel do not.

## work priorities | priorities, priority, work tab, incapable, cannot work
Each colonist does work types in priority order, 1 first, 4 last; off means never. A colonist incapable of a work type (from backstory or traits) can never do it. Work nobody can do does not get done.

## research | researching, research bench, technology
Research is done at a research bench by colonists with Research on; better benches and higher Intellectual skill are faster. A project can start once its prerequisites are finished; finished projects unlock buildings, recipes and crops.

## power | electricity, generator, battery, conduit
Powered buildings need a connection to a generator through conduits. Generators include wood or chemfuel burners, solar panels (daylight only) and wind turbines (when it blows); batteries store surplus for later. A short circuit can start a fire.

## beds | bed, bedroom, barracks, sleeping
Each colonist sleeps best in their own bed in their own room; sharing a room (barracks) or sleeping on the ground costs mood. A bed is assigned to its owner; a medical bed is for patients and prisoners' beds are for prisoners.

# Cards moved out of the always-on strategy (2026-11-28): looked up when the situation comes up.

## raids | raid, raiders, raid tactics, assault, melee rush, sniper, snipers
Raid threat grows with colony wealth and colonist count. Human raiders flee after losing 40-70% of their group; mechanoids never flee. Against an assault or melee rush: fighters at the chokepoint behind cover, up to 3 melee blockers just outside the door, shooters behind, spaced 1 tile apart. Kill order: grenadiers and rocket users, then breachers and sappers, then whoever is in melee with your shooters, then snipers. A sniper party: stay out of their line of sight, let them close in, then fight from cover.

## cover | cover values, sandbags, walls cover
Cover: walls up to 75%, sandbags 55%, rock chunks 50%, trees 25%. Cover fails against flanking, melee and explosions.

## sappers | sapper, breachers, breacher, digging raiders
Sappers and breachers dig or break through walls instead of using the entrance. Predict the dig point, wait behind cover there, and kill the digger first.

## drop pods | drop pod, drop pod raid, raiders from the sky
Drop pod raiders land inside or next to the base, so a killbox does not help. Draft the nearest armed colonists, move non-fighters into roofed rooms, and fight from doors and furniture. A roof over the base stops pods landing inside it only if it is thick rock.

## siege | sieges, mortar, mortars, siege camp
Sieges are possible from about 500 threat points. Raiders build a camp with mortars and assault in 1.5 to 3 days regardless. Do not sit in wooden buildings. Counter-mortar, or sortie with everyone before the camp is built.

## mechanoids | mechanoid, mechs, mech, scyther, centipede, lancer, pikeman, mech cluster
Mechanoids outrange colonists in the open: fight only from cover at the chokepoint. EMP stuns them. Hold scythers at the door, focus centipedes' weapons, rush pikemen with shields. Never wake a dormant mech cluster or an ancient danger without prepared cover, EMP and mortars.

## infestation | insects, insectoids, hive, hives, megaspider
Infestations come from hives under overhead mountain. Melee-block a chokepoint with armored fighters plus ranged support, or burn the hives in a sealed stone room. Destroy every hive. Prevention: no living space under overhead mountain, wall off unused mountain tiles, light tunnels.

## defense layout | killbox, killzone, chokepoint, turrets, defense
One bent, 1-tile-wide entrance that opens into a killzone; shooters stand behind walls or sandbags; turrets 3-4 tiles apart on a switchable grid. A killbox does not stop drop pods, sappers, breachers or sieges: roof the base and keep an inner room to fall back to.

## base layout | layout, kitchen layout, hospital, firebreak
Chain the freezer, kitchen and dining room together. Hospital near the entrance, off the raid path. A research lab in its own room. Power and batteries in stone rooms with firefoam poppers. A 2-tile firebreak around the base. No traffic through the kitchen or bedrooms.

## research order | research priorities, what to research, tech order
Research by the current problem. A default order: Batteries, Stonecutting, Microelectronics, Complex furniture; then Gunsmithing, Smithing, Machining, Gun turrets, Mortars, Flak armor; then Drug production, Medicine production, Air conditioning, Hi-tech bench, Multi-analyzer, Fabrication; then better armor and weapons, then the ship.

## biomes | biome, hot biome, cold biome, ice sheet, tundra, jungle, desert, tribal start, tribal
Hot: Passive cooler, then Air conditioning first. Cold or ice: Hydroponics with a sun lamp early; geothermal on geysers. Jungle: Penoxycyline and a hospital early. Desert: Moisture pump and Hydroponics. Tribal start: Electricity costs double; get Pemmican, Recurve bow, Stonecutting, Complex clothing and Smithing first.

## mood spiral | mood crisis, low mood, many breaks
Act when 2 or more colonists are under 35%, anyone under 20%, or the average under 45%: add recreation hours, serve fine meals, clean, light and furnish rooms, bury corpses, make sure tables exist, give people their own bedrooms, and postpone executions, risky quests and long shifts. Meal moods: lavish +12, fine +5, nutrient paste -4, raw -7 (berries are exempt).

## food spiral | starving, starvation, famine, food crisis
Act when food_days < 3, or < 5 and falling: harvest now, hunt safe game (never boomalopes, boomrats or predators), butcher surplus animals, cook simple meals or paste only, stop taming and capturing, buy food, and sow rice if at least 8 days remain before frost. A simple meal turns 10 raw items into 0.9 nutrition.

## trade numbers | what to sell, what to buy, silver reserve
Sell surplus art, textiles and drugs; buy components, medicine, then plasteel and advanced components. Keep 500 silver. Traders leave: trade first in a turn, and trade_offer before every trade.

## quests | quest, quest site, rewards
Take quests only when QUESTS says can; one that says can't (it needs a caravan; caravans are off) is declined with choose. No fights at quest sites yet.

## wealth and endings | wealth, growth, endings, ship, archonexus, royal ascent
Do not hoard: spend silver on armor, turrets, medicine and components. Before a big wealth jump, upgrade defense first. Grow only when calm (food_days ≥ 10, mood_avg ≥ 55, no raid, no disease). Endings (ship, Royal Ascent, Archonexus, Void Awakening, Mechhive) only with 15+ food days, a strong killzone, medicine and 6+ fighters.

## manhunters | manhunter, manhunting animals, mad animal, animal attack
Manhunting animals attack anyone outdoors and cannot open doors. They leave after 1 to 2 days. Everyone inside with doors shut is safe; shooting from inside or from cover is safe; melee in the open is not.
