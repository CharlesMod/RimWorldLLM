// A scratch directory deleted on Dispose (the fakes use it for their files).
using System;
using System.IO;
using System.Linq;

namespace RimWorldLLM.Tests.Mind
{
    /// <summary>A directory this test made, removed (only that directory) on dispose.</summary>
    public sealed class TempDir : IDisposable
    {
        public string Path { get; }
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "csmind-llm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public string Combine(params string[] parts) => System.IO.Path.Combine(new[] { Path }.Concat(parts).ToArray());
        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch (IOException) { }
        }
    }
}
