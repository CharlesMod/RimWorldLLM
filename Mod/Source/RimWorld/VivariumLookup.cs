using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RimWorld;
using RimWorldLLM.Bridge;
using Verse;

namespace RimWorldLLM
{
    /// <summary>lookup(topic): answers from the game's own definitions, what a player reads in the info cards, the architect menu and the
    /// research tab: a building, a work type, a research project, a recipe or a crop. Definitions only: nothing about the map beyond who
    /// can do a work type now. Read only, game thread.</summary>
    public sealed class VivariumLookup : ILookupHands
    {
        static string Norm(string s) => (s ?? "").Trim().ToLowerInvariant();

        static bool Named(string label, string defName, string q)
        {
            string l = Norm(label), n = Norm(defName);
            return l == q || n == q || l + "s" == q || (q.EndsWith("s", StringComparison.Ordinal) && l == q.Substring(0, q.Length - 1));
        }

        static bool Buildable(ThingDef d) => d.designationCategory != null;
        static bool Crop(ThingDef d) => d.plant != null && d.plant.Sowable;
        static string CropName(ThingDef d) => d.plant?.harvestedThingDef?.label ?? d.label;

        public JObject Lookup(string topic)
        {
            string q = Norm(topic);
            if (q.Length == 0) return Refused("lookup what? a building, work type, research project, recipe or crop");
            var things = DefDatabase<ThingDef>.AllDefsListForReading;
            var b = things.FirstOrDefault(d => Buildable(d) && Named(d.label, d.defName, q));
            if (b != null) return Text(Building(b));
            var c = things.FirstOrDefault(d => Crop(d) && (Named(d.label, d.defName, q) || Named(CropName(d), "", q)));
            if (c != null) return Text(CropText(c));
            var w = DefDatabase<WorkTypeDef>.AllDefsListForReading.FirstOrDefault(d => Named(d.labelShort, d.defName, q) || Named(d.gerundLabel, "", q) || Named(d.label, "", q));
            if (w != null) return Text(Work(w));
            var r = DefDatabase<ResearchProjectDef>.AllDefsListForReading.FirstOrDefault(d => Named(d.label, d.defName, q));
            if (r != null) return Text(Research(r));
            var rc = DefDatabase<RecipeDef>.AllDefsListForReading.FirstOrDefault(d => Named(d.label, d.defName, q) && d.AllRecipeUsers.Any());
            if (rc != null) return Text(Recipe(rc));
            // a name inside a longer one ("research bench" in "simple research bench"): the shortest such building, crop or project
            var bc = things.Where(d => Buildable(d) && Norm(d.label).Contains(q)).OrderBy(d => d.label.Length).FirstOrDefault();
            if (bc != null && q.Length >= 4) return Text(Building(bc));
            var rp = DefDatabase<ResearchProjectDef>.AllDefsListForReading.Where(d => Norm(d.label).Contains(q)).OrderBy(d => d.label.Length).FirstOrDefault();
            if (rp != null && q.Length >= 4) return Text(Research(rp));
            return Refused("no building, work type, research project, recipe or crop named \"" + topic.Trim() + "\"; nearest: " + string.Join(", ", LookupText.Nearest(q, Names(), 6)));
        }

        static IEnumerable<string> Names()
        {
            foreach (var d in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (Buildable(d)) yield return d.label;
                else if (Crop(d)) yield return CropName(d);
            }
            foreach (var d in DefDatabase<WorkTypeDef>.AllDefsListForReading) yield return d.labelShort;
            foreach (var d in DefDatabase<ResearchProjectDef>.AllDefsListForReading) yield return d.label;
            foreach (var d in DefDatabase<RecipeDef>.AllDefsListForReading) if (d.AllRecipeUsers.Any()) yield return d.label;
        }

        static JObject Text(string s) => new JObject { ["text"] = LookupText.Clip(s) };
        static JObject Refused(string s) => new JObject { ["refused"] = LookupText.Clip(s) };

        static string Building(ThingDef d)
        {
            var o = new List<string>();
            var cost = new List<string>();
            if (d.costList != null) cost.AddRange(d.costList.Where(x => x?.thingDef != null).Select(x => x.count + " " + x.thingDef.label));
            if (d.MadeFromStuff && d.costStuffCount > 0)
                cost.Add(d.costStuffCount + " of any " + string.Join(" or ", (d.stuffCategories ?? new List<StuffCategoryDef>()).Select(s => s.label)));
            o.Add("cost " + (cost.Count > 0 ? string.Join(", ", cost) : "nothing"));
            try
            {
                float work = d.GetStatValueAbstract(StatDefOf.WorkToBuild, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null);
                if (work > 0) o.Add("work to build " + LookupText.Num(work));
            }
            catch (Exception) { }
            if (d.constructionSkillPrerequisite > 0) o.Add("needs Construction " + d.constructionSkillPrerequisite);
            if (d.researchPrerequisites != null && d.researchPrerequisites.Count > 0)
                o.Add("research needed: " + string.Join(", ", d.researchPrerequisites.Select(x => x.label + (x.IsFinished ? " (done)" : " (not done)"))));
            float? pw = Power(d);
            if (pw != null && pw.Value > 0) o.Add("uses " + LookupText.Num(pw.Value) + " W of power");
            else if (pw != null && pw.Value < 0) o.Add("makes up to " + LookupText.Num(-pw.Value) + " W of power");
            string what = LookupText.FirstSentence(d.description);
            return LookupText.Cap(d.label) + " (building): " + string.Join("; ", o) + "." + (what.Length > 0 ? " " + what : "");
        }

        /// <summary>The power a building uses (negative: makes), read by name so it holds across game versions; null without a power comp.</summary>
        static float? Power(ThingDef d)
        {
            var cp = d.comps?.OfType<CompProperties_Power>().FirstOrDefault();
            if (cp == null) return null;
            var t = cp.GetType();
            const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                var p = t.GetProperty("PowerConsumption", F);
                if (p != null) return Convert.ToSingle(p.GetValue(cp, null));
                var f = t.GetField("basePowerConsumption", F);
                if (f != null) return Convert.ToSingle(f.GetValue(cp));
            }
            catch (Exception) { }
            return null;
        }

        static string CropText(ThingDef d)
        {
            var p = d.plant;
            var o = new List<string> { "grows in about " + LookupText.Num(p.growDays) + " days at full growth (slower in cold, dark or poor soil)" };
            if (p.sowMinSkill > 0) o.Add("needs Plants " + p.sowMinSkill + " to sow");
            if (p.harvestedThingDef != null) o.Add("yields about " + LookupText.Num(p.harvestYield) + " " + p.harvestedThingDef.label + " per plant");
            if (d.researchPrerequisites != null && d.researchPrerequisites.Count > 0) o.Add("research needed: " + string.Join(", ", d.researchPrerequisites.Select(x => x.label)));
            else if (p.sowResearchPrerequisites != null && p.sowResearchPrerequisites.Count > 0) o.Add("research needed: " + string.Join(", ", p.sowResearchPrerequisites.Select(x => x.label)));
            return LookupText.Cap(CropName(d)) + " (crop): " + string.Join("; ", o) + ". Fields are sown and harvested by colonists with Growing on, with no order.";
        }

        static string Work(WorkTypeDef w)
        {
            var covers = (w.workGiversByPriority ?? new List<WorkGiverDef>()).Select(g => g.label).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(8).ToList();
            var map = Find.CurrentMap != null && Find.CurrentMap.IsPlayerHome ? Find.CurrentMap : Find.Maps.FirstOrDefault(m => m.IsPlayerHome);
            var who = new List<string>();
            if (map != null)
                foreach (var p in map.mapPawns.FreeColonists)
                {
                    string n = p.LabelShort;
                    if (p.WorkTypeIsDisabled(w)) who.Add(n + " (cannot)");
                    else if (p.workSettings == null || !p.workSettings.EverWork) continue;
                    else { int pr = p.workSettings.GetPriority(w); who.Add(n + (pr > 0 ? " (" + pr + ")" : " (off)")); }
                }
            string what = LookupText.FirstSentence(w.description);
            return LookupText.Cap(w.labelShort) + " (work type): " + (what.Length > 0 ? what + " " : "") + (covers.Count > 0 ? "Covers: " + string.Join(", ", covers) + ". " : "")
                + "Colonists now: " + (who.Count > 0 ? string.Join(", ", who) : "none") + ".";
        }

        static string Research(ResearchProjectDef r)
        {
            var o = new List<string> { "cost " + LookupText.Num(r.CostApparent) + " points" };
            if (r.IsFinished) o.Add("finished");
            else if (r.ProgressPercent > 0) o.Add(LookupText.Num(r.ProgressPercent * 100) + "% done");
            o.Add("needs first: " + (r.prerequisites != null && r.prerequisites.Count > 0 ? string.Join(", ", r.prerequisites.Select(x => x.label + (x.IsFinished ? " (done)" : ""))) : "nothing"));
            if (r.requiredResearchBuilding != null) o.Add("needs a " + r.requiredResearchBuilding.label);
            var un = (r.UnlockedDefs ?? new List<Def>()).Select(x => x.label).Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(10).ToList();
            if (un.Count > 0) o.Add("unlocks: " + string.Join(", ", un));
            return LookupText.Cap(r.label) + " (research): " + string.Join("; ", o) + ".";
        }

        static string Recipe(RecipeDef r)
        {
            var o = new List<string>();
            if (r.ingredients != null && r.ingredients.Count > 0) o.Add("ingredients: " + string.Join(", ", r.ingredients.Select(i => i.Summary)));
            if (r.products != null && r.products.Count > 0) o.Add("makes: " + string.Join(", ", r.products.Where(x => x?.thingDef != null).Select(x => x.count + " " + x.thingDef.label)));
            o.Add("made at: " + string.Join(", ", r.AllRecipeUsers.Select(x => x.label).Distinct().Take(5)));
            if (r.workSkill != null) o.Add("skill: " + r.workSkill.label);
            if (r.skillRequirements != null && r.skillRequirements.Count > 0) o.Add("needs " + string.Join(", ", r.skillRequirements.Select(s => s.skill.label + " " + s.minLevel)));
            if (r.researchPrerequisite != null) o.Add("research needed: " + r.researchPrerequisite.label);
            return LookupText.Cap(r.label) + " (recipe): " + string.Join("; ", o) + ".";
        }
    }
}
