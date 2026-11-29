// Conditions the health word misses (heatstroke, hypothermia...), alerts that name who they are about, and the room temperature
// facts the temperature rules read. From the M1 run where a colonist died of heatstroke while his line said "fine".
using System.Linq;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind.RimWorld;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class HealthConditionsTests
    {
        static JObject Digest()
        {
            var d = (JObject)StewardTestData.Sample.DeepClone();
            var p = (JObject)((JArray)d["pawns"]).First(x => (string)x["role"] == "colonist" || x["role"] == null);
            p["health"] = "unwell";
            p["conditions"] = new JArray("heatstroke (serious)", "malnutrition (minor)");
            p["condition_defs"] = new JArray("Heatstroke", "Malnutrition");
            d["alerts"] = new JArray(new JObject { ["alert"] = "Alert_Heatstroke", ["label"] = "Heatstroke", ["critical"] = false, ["who"] = new JArray((string)p["name"]) });
            if (d["build"] is JObject b)
                b["rooms"] = new JArray(new JObject { ["id"] = 54, ["label"] = "barracks", ["roofed"] = true, ["temp_c"] = 37 },
                                        new JObject { ["id"] = 55, ["label"] = "porch", ["roofed"] = false, ["temp_c"] = 45 },
                                        new JObject { ["id"] = 56, ["label"] = "freezer", ["roofed"] = true, ["temp_c"] = -5 });
            return d;
        }

        [Fact]
        public void TheLineShowsTheConditionsAndTheAlertNamesWho()
        {
            var d = Digest();
            string name = (string)((JArray)d["pawns"]).First(x => x["conditions"] != null)["name"];
            string text = StewardDigest.RenderDigest(d);
            Assert.Contains("unwell: heatstroke (serious), malnutrition (minor)", text);
            Assert.Contains("Heatstroke (" + name + ")", text);
        }

        [Fact]
        public void FactsCountTheIllAndTheRoomExtremes()
        {
            var f = StewardRules.DeriveFacts(Digest());
            Assert.Equal(1L, f["heat_ill"]); Assert.Equal(0L, f["cold_ill"]);
            Assert.Equal(37.0, f["temp_max_room_c"]);                     // the unroofed porch does not count
            Assert.Equal(37.0, f["temp_min_room_c"]);                     // the freezer is meant to be cold
            var none = StewardRules.DeriveFacts((JObject)StewardTestData.Sample.DeepClone());
            Assert.Equal(0L, none["heat_ill"]);
        }

        [Fact]
        public void TheHeatstrokeAndHotRoomFactsFire()
        {
            string alerts = new StewardKit().PlaybookAlerts(Digest());
            Assert.Contains("health.heatstroke", alerts);
            Assert.Contains("temp.hot_rooms", alerts);
            Assert.DoesNotContain("health.hypothermia", alerts);
            Assert.DoesNotContain("temp.cold_rooms", alerts);                 // a freezer below 0C is not a cold room
        }
    }
}
