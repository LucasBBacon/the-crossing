using System.Text;
using Crossing.Core.Content;
using Crossing.Sim.Tools;
using Xunit;

namespace Crossing.Core.Tests;

public class StreamHandlesTests
{
    private const string Regenerate = "run `dotnet run --project src/Sim -- stream-handles`";

    private static readonly Lazy<ContentSet> Repository = new(() =>
        ContentLoader.Load(ContentDirectory.Read(Path.Combine(RepoRoot.Find(), "content"))));

    [Fact]
    public void Commited_handles_match_the_registry()
    {
        var committed = File.ReadAllBytes(Path.Combine(RepoRoot.Find(), "src", "Core", "Random", "StreamHandles.g.cs"));

        Assert.True(StreamHandlesWriter.Write(Repository.Value) ==
                    new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(committed),
            $"StreamHandles.g.cs is stale: {Regenerate}");
    }
}