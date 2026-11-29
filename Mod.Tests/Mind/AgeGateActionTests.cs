// The age gate on the narrator's actions: "in his bed" is a place there; every other term, and all speech, keeps the full gate.
using System.Collections.Generic;
using RimWorldLLM.Mind;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class AgeGateActionTests
    {
        static readonly HashSet<string> Minors = new HashSet<string> { "jarl" };

        [Theory]
        [InlineData("since I need to check if Jarl is in his bed and then resume construction", false)]
        [InlineData("since Jarl should rest in his own bed", false)]
        [InlineData("Jarl, come into my bed", true)]
        [InlineData("since Jarl needs to sleep with someone", true)]
        [InlineData("kiss Jarl", true)]
        [InlineData("Jarl is in his bed, and I love you", true)]
        [InlineData("Ileana is in her bed", false)]
        public void ActionsSetAsideOnlyTheBedAsAPlace(string text, bool blocked) => Assert.Equal(blocked, AgeGate.ActionViolation(text, Minors));

        [Fact]
        public void SpeechKeepsTheFullList() => Assert.True(AgeGate.Violation("Jarl is in his bed", false, Minors));
    }
}
