using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind.Llm;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class ContextSizeTests
    {
        [Fact]
        public async Task AnEnginesShapeComesFirst()
        {
            var c = Mock.Client(s => s.Path == "/engine/v1/status"
                ? MockResponse.Json(200, JObject.Parse(@"{""phase"":""ready"",""shape"":{""slots"":1,""ctx_per_slot"":32768}}"))
                : MockResponse.Json(200, JObject.Parse(@"{""default_generation_settings"":{""n_ctx"":8192}}")));
            Assert.Equal(32768, await ContextSize.ProbeAsync(c, "http://h:1/v1", "k"));
        }

        [Fact]
        public async Task APlainServersPropsAreTheFallback()
        {
            var c = Mock.Client(s => s.Path == "/props"
                ? MockResponse.Json(200, JObject.Parse(@"{""default_generation_settings"":{""n_ctx"":16384}}"))
                : MockResponse.Empty(404));
            Assert.Equal(16384, await ContextSize.ProbeAsync(c, "http://h:1/v1", ""));
        }

        [Fact]
        public async Task NothingKnownIsZero()
        {
            var c = Mock.Client(s => MockResponse.Empty(404));
            Assert.Equal(0, await ContextSize.ProbeAsync(c, "http://h:1/v1", ""));
        }
    }
}
