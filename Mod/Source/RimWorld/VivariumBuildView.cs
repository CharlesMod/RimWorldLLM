using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RimWorld;
using Verse;

namespace RimWorldLLM
{
    /// <summary>The digest's `build` block (docs/VIVARIUM.md): what the colony has built and what it could build.
    /// Vanilla reads only, nothing the player could not see in the UI. Each part is independent and dropped if it throws.</summary>
    public static class VivariumBuildView
    {
        const int MaxRooms = 12, MaxBenches = 8, MaxBills = 5, MaxRecipes = 8, MaxZones = 10, MaxStuff = 8, MaxPlants = 14, MaxFloors = 8, MaxAreas = 6, MaxAnimals = 8;
        static readonly HashSet<string> logged = new HashSet<string>();

        // The BASE line is worked out from the live map, then kept until the colony's buildings, blueprints or the hour change
        // (planning a few rooms on a big window costs tens of milliseconds; the digest is read every steward cycle).
        static string baseKey, baseLine;

        static string BaseLine(Map map)
        {
            string key = map.uniqueID + "/" + map.listerBuildings.allBuildingsColonist.Count + "/" +
                         map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Count + "/" +
                         map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame).Count + "/" + GenTicks.TicksGame / 2500;
            if (key == baseKey && baseLine != null) return baseLine;
            baseLine = RimWorldLLM.Bridge.BasePlanner.Describe(VivariumBaseRead.Read(map));
            baseKey = key;
            return baseLine;
        }

        static void Part(JObject o, string name, Func<JToken> f)
        {
            try { var t = f(); if (t != null) o[name] = t; }
            catch (Exception e) { if (logged.Add(name)) Log.Warning("[RimWorldLLM] digest build part '" + name + "' failed: " + e.Message); }
        }

        public static JObject Build(Map map)
        {
            var o = new JObject();
            int[] home = null;
            try { home = Home(map); } catch (Exception e) { if (logged.Add("home")) Log.Warning("[RimWorldLLM] digest build part 'home' failed: " + e.Message); }
            if (home != null) o["home"] = new JObject { ["x"] = home[0], ["z"] = home[1] };

            List<RoomInfo> rooms = null;
            try { rooms = ScanRooms(map); } catch (Exception e) { if (logged.Add("rooms")) Log.Warning("[RimWorldLLM] digest build part 'rooms' failed: " + e.Message); }
            if (rooms != null)
                o["rooms"] = new JArray(rooms.OrderByDescending(r => r.Imp).Take(MaxRooms).Select(r => new JObject
                {
                    ["id"] = r.Id, ["role"] = r.Role, ["label"] = r.Label, ["w"] = r.W, ["h"] = r.H, ["cells"] = r.Cells,
                    ["impressiveness"] = (int)Math.Round(r.Imp), ["bed"] = r.Bed, ["door"] = r.Door, ["roofed"] = r.Roofed, ["x"] = r.X, ["z"] = r.Z,
                    ["temp_c"] = r.TempC, ["mountain"] = r.Mountain, ["dirty"] = r.Dirty
                }));

            Part(o, "base", () => BaseLine(map));
            Part(o, "missing", () => new JArray(Missing(map, rooms)));
            Part(o, "planned", () => Planned(map));
            Part(o, "orders", () => Orders(map));
            Part(o, "order_groups", () => OrderGroups(map));
            Part(o, "benches", () => Benches(map));
            Part(o, "zones", () => Zones(map));
            Part(o, "can_build", () => new JArray(CanBuildWords()));
            Part(o, "stuff", () => Stuff(map));
            Part(o, "plants", () => Plants(map));
            Part(o, "floors", () => new JArray(RimWorldLLM.Bridge.FloorsPure.DigestWords(VivariumHands.Floors(), VivariumHands.StockOfMap(map), MaxFloors)));
            Part(o, "areas", () => Areas(map));
            Part(o, "animals", () => Animals(map));
            Part(o, "undoable", () => { var st = VivariumGame.State; return st == null ? null : new JValue(st.Ledger.Count); });
            if (home != null) Part(o, "ores", () => Ores(map, home));
            if (home != null) Part(o, "loose", () => Loose(map, home));
            return o;
        }

        class RoomInfo
        {
            public int Id, W, H, Cells, X, Z;
            public string Role, Label;
            public float Imp;
            public bool Bed, Door, Roofed, Bedroom, Mountain, Dirty;
            public int TempC;
            public HashSet<Pawn> Sleepers = new HashSet<Pawn>();
        }

        internal static int[] HomeOf(Map map) { try { return Home(map); } catch (Exception) { return null; } }

        internal static int[] Home(Map map)
        {
            var pts = new List<int[]>();
            foreach (var b in map.listerBuildings.allBuildingsColonist)
            {
                var bed = b as Building_Bed;
                if (bed != null && !bed.ForPrisoners && !bed.Medical) pts.Add(new[] { b.Position.x, b.Position.z });
            }
            if (pts.Count == 0)
                foreach (var p in map.mapPawns.FreeColonistsSpawned) pts.Add(new[] { p.Position.x, p.Position.z });
            return BuildView.HomeCenter(pts);
        }

        static List<RoomInfo> ScanRooms(Map map)
        {
            var list = new List<RoomInfo>();
            var seen = new HashSet<Room>();
            foreach (var region in map.regionGrid.AllRegions_NoRebuild_InvalidAllowed)
            {
                var r = region.Room;
                if (r == null || !seen.Add(r) || r.PsychologicallyOutdoors || r.Role == null || r.Role == RoomRoleDefOf.None || r.Fogged) continue;
                int n = r.CellCount;
                if (n < 4) continue;
                int minX = int.MaxValue, maxX = int.MinValue, minZ = int.MaxValue, maxZ = int.MinValue;
                IntVec3 mid = IntVec3.Invalid;
                var cells = r.Cells.ToList();
                foreach (var c in cells)
                {
                    if (c.x < minX) minX = c.x; if (c.x > maxX) maxX = c.x;
                    if (c.z < minZ) minZ = c.z; if (c.z > maxZ) maxZ = c.z;
                }
                float cx = (minX + maxX) / 2f, cz = (minZ + maxZ) / 2f, best = float.MaxValue;
                foreach (var c in cells)
                {
                    float d = (c.x - cx) * (c.x - cx) + (c.z - cz) * (c.z - cz);
                    if (d < best) { best = d; mid = c; }
                }
                var info = new RoomInfo
                {
                    Id = r.ID, Role = (r.Role.label ?? r.Role.defName).ToLowerInvariant(), W = maxX - minX + 1, H = maxZ - minZ + 1, Cells = n,
                    X = mid.x, Z = mid.z, Imp = r.GetStat(RoomStatDefOf.Impressiveness), Roofed = r.OpenRoofCount == 0,
                    Bedroom = r.Role == RoomRoleDefOf.Bedroom || r.Role == RoomRoleDefOf.Barracks
                };
                try
                {
                    info.TempC = (int)Math.Round(r.Temperature);
                    info.Dirty = NarratorExtras.IsDirty(r.GetStat(RoomStatDefOf.Cleanliness));
                    int look = 0;
                    foreach (var c in cells) { if (++look > 12) break; var roof = map.roofGrid.RoofAt(c); if (roof != null && roof.isThickRoof) { info.Mountain = true; break; } }
                }
                catch (Exception e) { if (logged.Add("room_extras")) Log.Warning("[RimWorldLLM] digest room extras failed: " + e.Message); }
                foreach (var t in r.ContainedAndAdjacentThings)
                    if (t is Building_Door) { info.Door = true; break; }
                foreach (var bed in r.ContainedBeds)
                {
                    info.Bed = true;
                    foreach (var p in bed.OwnersForReading) info.Sleepers.Add(p);
                }
                var owners = info.Sleepers.Where(p => p != null && p.Name != null).Select(p => p.Name.ToStringShort).ToList();
                info.Label = owners.Count == 1 && r.Role == RoomRoleDefOf.Bedroom ? owners[0] + "'s bedroom" : info.Role;
                list.Add(info);
            }
            return list;
        }

        const int MaxPlanned = 8;

        /// <summary>The colony's blueprints and frames (not built yet), by what they will be: [{"what":"stove","count":1}], most first.</summary>
        static JToken Planned(Map map)
        {
            var n = new Dictionary<string, int>();
            foreach (var g in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
                foreach (var t in map.listerThings.ThingsInGroup(g))
                {
                    if (t == null || t.Faction != Faction.OfPlayer) continue;
                    var d = VivariumHands.BuiltDef(t);
                    if (d == null) continue;
                    string l = d.label ?? d.defName;
                    int c; n.TryGetValue(l, out c); n[l] = c + 1;
                }
            return new JArray(n.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(MaxPlanned)
                .Select(kv => new JObject { ["what"] = kv.Key, ["count"] = kv.Value }));
        }

        const int MaxOrders = 6;

        /// <summary>The narrator's own recent placements (its undo ledger), newest first, each with what became of it:
        /// [{"what":note,"state":"blueprint"|"building"|"built"|"gone"|"done","hours":age}]. Blueprints count by root cell.</summary>
        static JToken Orders(Map map)
        {
            var st = VivariumGame.State;
            if (st == null || st.Ledger.Count == 0) return null;
            var a = new JArray();
            var es = st.Ledger.Entries;
            for (int i = es.Count - 1; i >= 0 && a.Count < MaxOrders; i--)
            {
                var e = es[i];
                int bp = 0, fr = 0, built = 0, gone = 0, other = 0;
                foreach (var m in e.Marks)
                {
                    if (m.Map != map.uniqueID) continue;
                    if (m.Kind != "blueprint") { other++; continue; }
                    for (int k = 0; k + 1 < m.Cells.Count; k += 2)
                    {
                        var c = new IntVec3(m.Cells[k], 0, m.Cells[k + 1]);
                        if (!c.InBounds(map)) { gone++; continue; }
                        string s = "gone";
                        foreach (var t in c.GetThingList(map))
                        {
                            if (t is Blueprint) { var d = VivariumHands.BuiltDef(t); if (d != null && d.defName == m.Def) { s = "blueprint"; break; } }
                            else if (t is Frame) { var d = VivariumHands.BuiltDef(t); if (d != null && d.defName == m.Def) { s = "building"; break; } }
                            else if (t.def.defName == m.Def) { s = "built"; break; }
                        }
                        if (s == "blueprint") bp++; else if (s == "building") fr++; else if (s == "built") built++; else gone++;
                    }
                }
                if (bp + fr + built + gone + other == 0) continue;     // nothing on this map
                string state = bp > 0 ? "blueprint" : fr > 0 ? "building" : built > 0 ? "built" : other > 0 ? "done" : "gone";
                string note = e.Note ?? e.Verb ?? "";
                if (note.Length > 70) note = note.Substring(0, 67) + "...";
                a.Add(new JObject { ["what"] = note, ["state"] = state, ["hours"] = Math.Max(0, (GenTicks.TicksGame - e.Tick) / 2500) });
            }
            return a.Count > 0 ? a : null;
        }

        const int MaxLedgerScan = 200;

        /// <summary>Every blueprint cell in the narrator's ledger (newest MaxLedgerScan entries) with its state, for the grouped orders.</summary>
        static List<OrderCell> OrderCells(Map map)
        {
            var st = VivariumGame.State;
            var cells = new List<OrderCell>();
            if (st == null || st.Ledger.Count == 0) return cells;
            var es = st.Ledger.Entries;
            for (int i = es.Count - 1, seen = 0; i >= 0 && seen < MaxLedgerScan; i--, seen++)
            {
                var e = es[i];
                foreach (var m in e.Marks)
                {
                    if (m.Map != map.uniqueID || m.Kind != "blueprint") continue;
                    var def = DefDatabase<ThingDef>.GetNamedSilentFail(m.Def);
                    for (int k = 0; k + 1 < m.Cells.Count; k += 2)
                    {
                        var c = new IntVec3(m.Cells[k], 0, m.Cells[k + 1]);
                        string s = "gone";
                        if (c.InBounds(map))
                            foreach (var t in c.GetThingList(map))
                            {
                                if (t is Blueprint) { var d = VivariumHands.BuiltDef(t); if (d != null && d.defName == m.Def) { s = "blueprint"; break; } }
                                else if (t is Frame) { var d = VivariumHands.BuiltDef(t); if (d != null && d.defName == m.Def) { s = "building"; break; } }
                                else if (t.def.defName == m.Def) { s = "built"; break; }
                            }
                        cells.Add(new OrderCell { Def = m.Def, Label = def != null ? def.label : m.Def, State = s, Hours = Math.Max(0, (GenTicks.TicksGame - e.Tick) / 2500), X = c.x, Z = c.z });
                    }
                }
            }
            return cells;
        }

        /// <summary>{"groups": [{what, placed, blueprint, building, built, gone, first_hours, colony_total, colony_free?}], "open": [{what, state, hours, x, z, cause}]}.</summary>
        static JToken OrderGroups(Map map)
        {
            var cells = OrderCells(map);
            if (cells.Count == 0) return null;
            var groups = new JArray();
            foreach (var g in BuildView.GroupOrders(cells))
            {
                var o = new JObject { ["what"] = g.What, ["placed"] = g.Placed, ["blueprint"] = g.Blueprint, ["building"] = g.Building, ["built"] = g.Built, ["gone"] = g.Gone, ["first_hours"] = g.FirstHours };
                var def = DefDatabase<ThingDef>.GetNamedSilentFail(g.Def);
                if (def != null && def.category == ThingCategory.Building)
                {
                    var have = map.listerBuildings.allBuildingsColonist.Where(b => b.def == def).ToList();
                    o["colony_total"] = have.Count;
                    if (typeof(Building_Bed).IsAssignableFrom(def.thingClass))
                        o["colony_free"] = have.OfType<Building_Bed>().Count(b => !b.ForPrisoners && !b.Medical && b.OwnersForReading.Count == 0);
                }
                groups.Add(o);
            }
            VivariumStuck.Stuck(map);       // fills the site causes for this tick
            var open = new JArray();
            foreach (var c in BuildView.OpenOrders(cells))
            {
                string cause; VivariumStuck.SiteCauses.TryGetValue(VivariumStuck.CellKey(c.X, c.Z), out cause);
                var o = new JObject { ["what"] = c.Label, ["state"] = c.State, ["hours"] = c.Hours, ["x"] = c.X, ["z"] = c.Z };
                if (!string.IsNullOrEmpty(cause)) o["cause"] = cause;
                open.Add(o);
            }
            return new JObject { ["groups"] = groups, ["open"] = open };
        }

        /// <summary>"the colony now has bed 9 built, 2 blueprints (3 colonists)": what exists of a def right after a placement.</summary>
        public static string Have(Map map, ThingDef def)
        {
            if (map == null || def == null) return null;
            int built = map.listerBuildings.allBuildingsColonist.Count(b => b.def == def);
            int planned = 0;
            foreach (var g in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
                foreach (var t in map.listerThings.ThingsInGroup(g)) if (t.Faction == Faction.OfPlayer && VivariumHands.BuiltDef(t) == def) planned++;
            string s = "the colony now has " + def.label + " " + built + " built, " + planned + (planned == 1 ? " planned or being built" : " planned or being built");
            if (typeof(Building_Bed).IsAssignableFrom(def.thingClass)) s += " (" + map.mapPawns.FreeColonistsSpawnedCount + " colonists)";
            return s;
        }

        /// <summary>Def names the colony has built or planned (blueprints and frames count: the item is on its way).</summary>
        static HashSet<string> BuiltOrPlanned(Map map)
        {
            var s = new HashSet<string>(StringComparer.Ordinal);
            foreach (var b in map.listerBuildings.allBuildingsColonist) s.Add(b.def.defName);
            foreach (var g in new[] { ThingRequestGroup.Blueprint, ThingRequestGroup.BuildingFrame })
                foreach (var t in map.listerThings.ThingsInGroup(g))
                {
                    if (t == null || t.Faction != Faction.OfPlayer) continue;
                    var d = VivariumHands.BuiltDef(t);
                    if (d != null) s.Add(d.defName);
                }
            return s;
        }

        static IEnumerable<string> Missing(Map map, List<RoomInfo> rooms)
        {
            var colonists = map.mapPawns.FreeColonists.ToList();
            var housed = new HashSet<Pawn>();
            if (rooms != null)
                foreach (var r in rooms) if (r.Roofed && r.Bedroom) foreach (var p in r.Sleepers) housed.Add(p);
            int noRoom = colonists.Count(p => !housed.Contains(p));
            var owned = new HashSet<Pawn>();
            int free = 0;
            foreach (var b in map.listerBuildings.allBuildingsColonist)
            {
                var bed = b as Building_Bed;
                if (bed == null || bed.ForPrisoners || bed.Medical) continue;
                var ow = bed.OwnersForReading;
                if (ow.Count == 0) free++; else foreach (var p in ow) owned.Add(p);
            }
            int noBed = colonists.Count(p => !owned.Contains(p));
            var unhoused = colonists.Where(p => !housed.Contains(p)).Select(p =>
                new KeyValuePair<string, int>(p.LabelShort, p.ownership != null && p.ownership.OwnedBed != null ? p.ownership.OwnedBed.thingIDNumber : 0)).ToList();
            int freeRoofed = 0;
            foreach (var b in map.listerBuildings.allBuildingsColonist)
            {
                var bed = b as Building_Bed;
                if (bed == null || bed.ForPrisoners || bed.Medical || bed.OwnersForReading.Count > 0) continue;
                var room = bed.GetRoom();
                if (room != null && !room.PsychologicallyOutdoors && room.OpenRoofCount == 0) freeRoofed++;
            }
            var things = map.listerBuildings.allBuildingsColonist;
            var bop = BuiltOrPlanned(map);
            Func<string, bool> has = def => bop.Contains(def);
            bool stove = has("ElectricStove") || has("FueledStove") || has("Campfire");
            bool stockpile = map.zoneManager.AllZones.OfType<Zone_Stockpile>().Any();
            bool freezer = has("Cooler");        // a cooler built or planned: the freezer is on its way, even before it is cold and stocked
            foreach (var t in map.listerThings.ThingsInGroup(ThingRequestGroup.FoodSourceNotPlantOrTree).Take(300))
            {
                var r = t.GetRoom();
                if (r != null && !r.PsychologicallyOutdoors && !r.UsesOutdoorTemperature && r.Temperature <= 0f) { freezer = true; break; }
            }
            var can = new HashSet<string>(CanBuildWords(), StringComparer.OrdinalIgnoreCase);
            var input = new MissingInput
            {
                Colonists = colonists.Count, ColonistsWithoutRoofedRoom = noRoom, ColonistsWithoutBed = noBed, BedsFree = free,
                Unhoused = unhoused, FreeBedsRoofed = freeRoofed,
                HasStove = stove, HasFoodStockpile = stockpile, HasFreezer = freezer, CanBuildCooler = can.Contains("cooler"),
                HasDiningTable = bop.Any(n => n.StartsWith("Table", StringComparison.Ordinal) && DefDatabase<ThingDef>.GetNamedSilentFail(n)?.surfaceType == SurfaceType.Eat),
                HasGrowZone = map.zoneManager.AllZones.OfType<Zone_Growing>().Any(),
                HasResearchBench = bop.Any(n => { var d = DefDatabase<ThingDef>.GetNamedSilentFail(n); return d != null && d.thingClass != null && typeof(Building_ResearchBench).IsAssignableFrom(d.thingClass); })
            };
            return BuildView.Missing(input);
        }

        static JToken Benches(Map map)
        {
            var arr = new JArray();
            foreach (var b in map.listerBuildings.allBuildingsColonist.OfType<Building_WorkTable>())
            {
                if (arr.Count >= MaxBenches) break;
                var o = new JObject { ["id"] = b.thingIDNumber, ["label"] = b.def.label };
                var room = b.GetRoom();
                if (room != null && !room.PsychologicallyOutdoors && room.Role != null && room.Role != RoomRoleDefOf.None) o["room"] = room.Role.LabelCap.ToString();
                o["bills"] = new JArray(b.BillStack.Bills.Take(MaxBills).Select(BillText));
                o["recipes"] = new JArray(b.def.AllRecipes.Where(r => r.AvailableNow).Take(MaxRecipes).Select(r => r.label));
                arr.Add(o);
            }
            return arr;
        }

        static string BillText(Bill bill)
        {
            string s = bill.recipe.label;
            var p = bill as Bill_Production;
            if (p != null)
            {
                if (p.repeatMode == BillRepeatModeDefOf.RepeatCount) s += " x" + p.repeatCount;
                else if (p.repeatMode == BillRepeatModeDefOf.TargetCount) s += " until " + p.targetCount;
                else if (p.repeatMode == BillRepeatModeDefOf.Forever) s += " forever";
            }
            if (bill.suspended) s += " (suspended)";
            return s;
        }

        static JToken Zones(Map map)
        {
            var arr = new JArray();
            foreach (var z in map.zoneManager.AllZones)
            {
                if (arr.Count >= MaxZones) break;
                var g = z as Zone_Growing;
                var s = z as Zone_Stockpile;
                if (g != null)
                {
                    var plant = g.GetPlantDefToGrow();
                    var o = new JObject { ["id"] = z.ID, ["kind"] = "grow", ["label"] = z.label, ["cells"] = z.Cells.Count };
                    if (plant != null) o["plant"] = RimWorldLLM.Bridge.ZonesPure.CropWord(plant.defName, plant.label);
                    arr.Add(o);
                }
                else if (s != null)
                    arr.Add(new JObject { ["id"] = z.ID, ["kind"] = "stockpile", ["label"] = z.label, ["cells"] = z.Cells.Count, ["preset"] = Preset(s), ["priority"] = s.GetStoreSettings().Priority.ToString().ToLowerInvariant() });
            }
            var basins = VivariumHands.HydroBasins(map);
            if (basins.Count > 0)
            {
                var hp = basins[0].GetPlantDefToGrow();
                var ho = new JObject { ["kind"] = "hydroponics", ["label"] = "hydroponics", ["cells"] = basins.Count };
                if (hp != null) ho["plant"] = RimWorldLLM.Bridge.ZonesPure.CropWord(hp.defName, hp.label);
                arr.Add(ho);
            }
            return arr;
        }

        /// <summary>The allowed areas by name and cell count (the area tool's names).</summary>
        static JToken Areas(Map map)
        {
            var arr = new JArray();
            foreach (var a in map.areaManager.AllAreas.OfType<Area_Allowed>())
            {
                if (arr.Count >= MaxAreas) break;
                arr.Add(new JObject { ["name"] = a.Label, ["cells"] = a.TrueCount });
            }
            return arr;
        }

        /// <summary>The names of the colony's animals (the area tool can restrict them).</summary>
        static JToken Animals(Map map)
        {
            var names = new List<string>();
            foreach (var p in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
                if (p.RaceProps.Animal && !p.Dead && p.playerSettings != null && !names.Contains(p.LabelShort)) names.Add(p.LabelShort);
            return new JArray(names.Take(MaxAnimals));
        }

        internal static string Preset(Zone_Stockpile s)
        {
            var f = s.GetStoreSettings().filter;
            var allowed = f.AllowedThingDefs.ToList();
            if (allowed.Count == 0) return "none";
            if (allowed.All(d => d.IsMedicine)) return "meds";
            if (allowed.All(d => d.IsNutritionGivingIngestible)) return "food";
            if (allowed.All(d => d.IsWithinCategory(ThingCategoryDefOf.ResourcesRaw))) return "raw";
            return allowed.Count >= 100 ? "all" : "mixed";
        }

        static IEnumerable<string> CanBuildWords()
        {
            foreach (var kv in RimWorldLLM.Bridge.BuildPure.ThingAliases)
            {
                foreach (var name in kv.Value)
                {
                    var def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                    if (def == null) continue;
                    if (def.BuildableByPlayer && def.IsResearchFinished) yield return kv.Key;
                    break;
                }
            }
        }

        static JToken Stuff(Map map)
        {
            var rows = new List<KeyValuePair<string, int>>();
            foreach (var kv in RimWorldLLM.Bridge.BuildPure.StuffAliases)
            {
                var def = DefDatabase<ThingDef>.GetNamedSilentFail(kv.Value);
                if (def == null) continue;
                int n = VivariumLoose.Usable(map, def);
                if (n > 0) rows.Add(new KeyValuePair<string, int>(kv.Key, n));
            }
            return new JArray(rows.OrderByDescending(r => r.Value).Take(MaxStuff).Select(r => new JObject { ["stuff"] = r.Key, ["count"] = r.Value }));
        }

        static JToken Plants(Map map)
        {
            // every sowable, researched crop (labels as the model says them), food crops first, then the aliased ones
            var words = new List<string>();
            var rows = VivariumHands.Crops().Where(c => c.Ground && c.Research == null).Select(c =>
            {
                var d = DefDatabase<ThingDef>.GetNamedSilentFail(c.Def);
                bool food = d != null && d.plant != null && d.plant.harvestedThingDef != null && d.plant.harvestedThingDef.IsNutritionGivingIngestible;
                string w = RimWorldLLM.Bridge.ZonesPure.CropWord(c.Def, c.Label);
                bool alias = RimWorldLLM.Bridge.BuildPure.PlantAliases.ContainsKey(w);
                return new { w, rank = (food ? 0 : 2) + (alias ? 0 : 1) };
            }).OrderBy(r => r.rank).ThenBy(r => r.w, StringComparer.Ordinal);
            foreach (var r in rows) { if (words.Count >= MaxPlants) break; if (!words.Contains(r.w)) words.Add(r.w); }
            return new JArray(words);
        }

        static JToken Loose(Map map, int[] home)
        {
            return new JArray(VivariumStuck.LoosePiles(map, home).Take(BuildView.MaxPiles).Select(p =>
            {
                var o = new JObject { ["label"] = p.Label, ["count"] = p.Count, ["dist"] = p.Dist, ["dir"] = p.Dir, ["forbidden"] = p.Forbidden };
                if (p.Store != null) o["store"] = p.Store;
                return o;
            }));
        }

        static JToken Ores(Map map, int[] home)
        {
            var cells = new List<OreCell>();
            foreach (var b in map.listerThings.AllThings)
            {
                if (b.def.building == null || !b.def.building.isResourceRock || b.def.building.mineableThing == null) continue;
                var c = b.Position;
                if (map.fogGrid.IsFogged(c)) continue;
                if (Math.Abs(c.x - home[0]) > BuildView.OreRadius || Math.Abs(c.z - home[1]) > BuildView.OreRadius) continue;
                cells.Add(new OreCell(b.def.building.mineableThing.label, c.x, c.z));
            }
            return new JArray(BuildView.GroupOres(cells, home[0], home[1]).Select(g => new JObject { ["ore"] = g.Ore, ["cells"] = g.Cells, ["dist"] = g.Dist }));
        }
    }
}
