using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorldLLM.Bridge;
using Verse;
using Verse.AI;

namespace RimWorldLLM
{
    /// <summary>Command tools, allow: unforbid the forbidden stacks of a kind (docs/VIVARIUM.md). Game thread.
    /// Only loose stacks the colony can see (not fogged, the loose scan) and a colonist can reach.</summary>
    public sealed partial class VivariumHands
    {
        const int AllowMaxStacks = 200;

        public HandResult Allow(CmdArgs a)
        {
            string what = ((a == null ? null : a.Value) ?? "").Trim().ToLowerInvariant();
            return Described(AllowDo(what), () => CommandPure.AllowWhat(what));
        }

        const float HostileRadius = 15f;

        /// <summary>An active hostile (pawn or turret, not downed, not dormant) within HostileRadius of the cell.</summary>
        static bool NearHostile(Map map, IntVec3 c)
        {
            foreach (var t in map.attackTargetsCache.TargetsHostileToColony)
            {
                var th = t.Thing;
                if (th == null || !th.Spawned || th.Position.Fogged(map)) continue;
                if (th is Pawn p && (p.Downed || p.Dead)) continue;
                var dorm = th.TryGetComp<CompCanBeDormant>();
                if (dorm != null && !dorm.Awake) { if (th.Position.InHorDistOf(c, HostileRadius)) return true; continue; }   // a sleeping cluster: walking in wakes it
                if (th.Position.InHorDistOf(c, HostileRadius)) return true;
            }
            return false;
        }

        HandResult AllowDo(string what)
        {
            try
            {
                if (what.Length == 0) return HandResult.No("say what to allow: " + string.Join(", ", CommandPure.AllowKinds) + ", or an item");
                var map = HomeMap();
                if (map == null) return HandResult.No("there is no colony map");
                var colonist = map.mapPawns.FreeColonistsSpawned.FirstOrDefault(p => !p.Downed);
                var counts = new Dictionary<string, int>();
                int stacks = 0, unreachable = 0, nearDanger = 0;
                var scan = VivariumLoose.Get(map);
                foreach (var t in scan.Things.ToList())
                {
                    if (stacks >= AllowMaxStacks) break;
                    if (t == null || t.Destroyed || !t.Spawned || !t.IsForbidden(Faction.OfPlayer)) continue;
                    string cat = VivariumDigest.ResCategory(t.def);
                    if (!CommandPure.AllowMatches(what, cat, t.def.label)) continue;
                    // "all" (or a kind) never takes drugs or unsorted things: the player may have forbidden them on purpose
                    if (!CommandPure.AllowNamesLabel(what, t.def.label) && (t.def.IsDrug || cat == "other")) continue;
                    if (NearHostile(map, t.Position)) { nearDanger++; continue; }
                    if (colonist != null && !colonist.CanReach(t, PathEndMode.Touch, Danger.Some)) { unreachable++; continue; }
                    t.SetForbidden(false, warnOnFail: false);
                    string l = t.def.label ?? t.def.defName;
                    int n; counts.TryGetValue(l, out n); counts[l] = n + t.stackCount;
                    stacks++;
                }
                if (counts.Count == 0 && Array.IndexOf(CommandPure.AllowKinds, what) < 0 && what != "everything")
                {   // a named item that is not a resource: a gun, a parka, a #id from find
                    int id = 0;
                    bool byId = what.StartsWith("#") && int.TryParse(what.Substring(1), out id);
                    foreach (var t in map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver).ToList())
                    {
                        if (stacks >= AllowMaxStacks) break;
                        if (t == null || !t.Spawned || t.Position.Fogged(map) || !t.IsForbidden(Faction.OfPlayer)) continue;
                        if (byId ? t.thingIDNumber != id : !CommandPure.AllowNamesLabel(what, t.def.label)) continue;
                        if (t is Corpse c && c.InnerPawn != null && c.InnerPawn.Faction == Faction.OfPlayer && !byId) continue;
                        if (NearHostile(map, t.Position)) { nearDanger++; continue; }
                        if (colonist != null && !colonist.CanReach(t, PathEndMode.Touch, Danger.Some)) { unreachable++; continue; }
                        t.SetForbidden(false, warnOnFail: false);
                        string l = t.def.label ?? t.def.defName;
                        int n; counts.TryGetValue(l, out n); counts[l] = n + t.stackCount;
                        stacks++;
                    }
                }
                VivariumLoose.Invalidate();
                if (counts.Count == 0)
                {
                    var left = scan.Forbidden.Where(kv => kv.Value > 0).Select(kv => kv.Key.label ?? kv.Key.defName).Take(6).ToList();
                    return HandResult.No(nearDanger > 0 ? "the forbidden " + what + " lies near enemies or turrets; leave it until it is safe"
                        : unreachable > 0 ? "the forbidden " + what + " is out of reach"
                        : "nothing forbidden matches " + what + "; forbidden now: " + (left.Count == 0 ? "nothing" : string.Join(", ", left)));
                }
                return HandResult.Done("allowed " + string.Join(", ", counts.OrderByDescending(k => k.Value).Select(k => k.Value + " " + k.Key)) + " for hauling and use"
                    + (unreachable > 0 ? " (" + unreachable + " stacks out of reach stay forbidden)" : "")
                    + (nearDanger > 0 ? " (" + nearDanger + " stacks near enemies stay forbidden)" : ""));
            }
            catch (Exception e) { return Failed(e); }
        }
    }
}
