// From the M1 run 2 dig: 43 refusals hauling a dead colonist to a dump (the game's dumps refuse colonists' bodies), and
// inspect calls on the cells that zone replies print ("#105,143").
using RimWorldLLM.Bridge;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class HaulAndCellTests
    {
        [Fact]
        public void AColonistsBodyIsSentToAGrave()
        {
            string s = NarratorWork.NoStorageText("Jarl (dead)", "colonist", 0);
            Assert.Contains("grave", s);
            Assert.Contains("a dump never takes it", s);
            Assert.Contains("thing grave", s);
            Assert.Contains("forbidden, unreachable", NarratorWork.NoStorageText("Jarl (dead)", "colonist", 2));
        }

        [Fact]
        public void OtherBodiesAreSentToADumpAndOtherThingsToAStockpile()
        {
            Assert.Contains("zone kind dump", NarratorWork.NoStorageText("raider (dead)", "corpse", 0));
            Assert.StartsWith("no storage accepts 40 wood", NarratorWork.NoStorageText("40 wood", null, 0));
        }

        [Theory]
        [InlineData("#105,143", 105, 143)]
        [InlineData("(105,143)", 105, 143)]
        [InlineData("105, 143", 105, 143)]
        [InlineData("at 7,9", 7, 9)]
        public void CellsAreRead(string q, int x, int z)
        {
            Assert.True(InspectNames.TryCell(q, out int gx, out int gz));
            Assert.Equal(x, gx); Assert.Equal(z, gz);
        }

        [Theory]
        [InlineData("pawn:Delgado", "Delgado")]
        [InlineData("colonist: Ileana", "Ileana")]
        [InlineData("room:5", "room 5")]
        [InlineData("zone=3", "zone 3")]
        [InlineData("Delgado", "Delgado")]
        [InlineData("the kitchen", "the kitchen")]
        public void KindPrefixesAreDropped(string q, string want)
        {
            Assert.Equal(want, InspectNames.StripKind(q));
        }

        [Theory]
        [InlineData("#105")]
        [InlineData("Jarl")]
        [InlineData("room 5")]
        [InlineData("1,2,3")]
        public void OtherTargetsAreNotCells(string q)
        {
            Assert.False(InspectNames.TryCell(q, out _, out _));
        }
    }
}
