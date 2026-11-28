using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace RimWorldLLM.Mind.Llm
{
    /// <summary>The context one request may use on the server at baseUrl: an engine's shape (ctx_per_slot), else a llama-server's
    /// /props (n_ctx of a slot). 0 when the server says neither or cannot be reached.</summary>
    public static class ContextSize
    {
        public static async Task<int> ProbeAsync(HttpClient http, string baseUrl, string apiKey)
        {
            var headers = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(apiKey)) headers["Authorization"] = "Bearer " + apiKey;
            string b = (baseUrl ?? "").TrimEnd('/');
            try
            {
                var r = await HttpUtil.GetAsync(http, LlmWire.EngineStatusUrl(b), headers, 3.0).ConfigureAwait(false);
                if (r.Status == 200 && r.Json() is JObject o && o["shape"] is JObject sh && sh["ctx_per_slot"] != null
                    && sh["ctx_per_slot"].Type == JTokenType.Integer && (int)sh["ctx_per_slot"] > 0)
                    return (int)sh["ctx_per_slot"];
            }
            catch (Exception) { }
            try
            {
                var r = await HttpUtil.GetAsync(http, LlmWire.RemoveV1(b) + "/props", headers, 3.0).ConfigureAwait(false);
                if (r.Status == 200 && r.Json() is JObject p && p["default_generation_settings"] is JObject g && g["n_ctx"] != null
                    && g["n_ctx"].Type == JTokenType.Integer && (int)g["n_ctx"] > 0)
                    return (int)g["n_ctx"];
            }
            catch (Exception) { }
            return 0;
        }
    }
}
