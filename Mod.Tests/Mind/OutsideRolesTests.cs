using RimWorldLLM.Bridge;
using Xunit;

namespace RimWorldLLM.Tests
{
    public class OutsideRolesTests
    {
        [Theory]
        [InlineData(null, "steward")]
        [InlineData("", "steward")]
        [InlineData("steward", "steward")]
        [InlineData(" Narrator ", "narrator")]
        [InlineData("COLONIST", "colonist")]
        [InlineData("bogus", null)]
        public void ParseDefaultsToSteward(string q, string want) { Assert.Equal(want, OutsideRoles.Parse(q)); }

        [Fact]
        public void AttachedIsPerRoleAndLapsesAfterTheGap()
        {
            long now = 0;
            var r = new OutsideRoles(() => now);
            Assert.False(r.IsAttached(OutsideRoles.Narrator));
            Assert.True(double.IsPositiveInfinity(r.QuietS(OutsideRoles.Narrator)));
            r.Begin(OutsideRoles.Narrator);
            Assert.True(r.IsAttached(OutsideRoles.Narrator));
            Assert.False(r.IsAttached(OutsideRoles.Steward));
            r.End(OutsideRoles.Narrator);
            Assert.True(r.IsAttached(OutsideRoles.Narrator));
            now += (long)(Const.OutsideGapS * System.Diagnostics.Stopwatch.Frequency) + 1;
            Assert.False(r.IsAttached(OutsideRoles.Narrator));
        }

        [Fact]
        public void ColonistIsItsOwnSlot()
        {
            var r = new OutsideRoles();
            r.Begin(OutsideRoles.Colonist);
            Assert.True(r.IsAttached(OutsideRoles.Colonist));
            Assert.False(r.IsAttached(OutsideRoles.Narrator));
            Assert.False(r.IsAttached(OutsideRoles.Steward));
            r.End(OutsideRoles.Colonist);
        }

        [Fact]
        public void ColonistsHeldFollowsTheSharedRoles()
        {
            var r = new OutsideRoles();
            OutsideRoles.Shared = r;
            try
            {
                Assert.False(OutsideRoles.ColonistsHeld);
                r.Begin(OutsideRoles.Colonist);
                Assert.True(OutsideRoles.ColonistsHeld);
                Assert.False(OutsideRoles.NarratorHeld);
                r.End(OutsideRoles.Colonist);
            }
            finally { OutsideRoles.Shared = null; }
        }

        [Fact]
        public void NarratorHeldFollowsTheSharedRoles()
        {
            var r = new OutsideRoles();
            OutsideRoles.Shared = r;
            Assert.False(OutsideRoles.NarratorHeld);
            r.Begin(OutsideRoles.Narrator);
            Assert.True(OutsideRoles.NarratorHeld);
            r.End(OutsideRoles.Narrator);
            OutsideRoles.Shared = null;
        }
    }
}
