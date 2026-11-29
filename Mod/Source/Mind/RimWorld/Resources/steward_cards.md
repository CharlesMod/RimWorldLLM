# Mechanics cards for the lookup tool. Each card starts with "## name | alias, alias" and is a few plain statements of how the
# game works: no advice, no hidden map facts, nothing about future events. Lines starting with # outside a card are comments.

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
Wounds and illnesses are tended by colonists with Doctor on, best in a bed in a clean room. Medicine raises tend quality (herbal, then industrial, then glitterworld); the medical policy says what may be used. Bleeding wounds left untended can kill; an illness is a race between immunity and the illness.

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
