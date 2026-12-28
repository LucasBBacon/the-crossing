using System.Text;
using Crossing.Core.Content;
using Crossing.Sim.Tools;

// Commands: `name-list` exports the naming-pass appendix to content/naming);
// `content-hashes` writes src/Core/Content/ContentHashes.g.cs from content/;
// `stream-handles` writes src/Core/Random/StreamHandles.g.cs from content/registry/streams.json (M1-05).
if (args is ["name-list"])
{
    var root = FindRepoRoot();
    var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    var appendix =
        utf8.GetString(File.ReadAllBytes(Path.Combine(root, "docs", "requirements", "naming-pass-name-list.md")));
    var entries = NameListExporter.Parse(appendix);

    var naming = Path.Combine(root, "content", "naming");
    Directory.CreateDirectory(naming);
    File.WriteAllBytes(Path.Combine(naming, "name_list.json"), utf8.GetBytes(NameListExporter.ToNameListJson(entries)));
    File.WriteAllBytes(Path.Combine(naming, "retired_names.json"),
        utf8.GetBytes(NameListExporter.ToRetiredNamesJson(entries)));
    Console.WriteLine(
        $"Wrote {entries.Length} entries and {NameListExporter.Retired(entries).Length} retired names to content/naming.");
    return 0;
}

if (args is ["content-hashes"])
{
    var root = FindRepoRoot();
    var content = Path.Combine(root, "content");
    var files = ContentDirectory.Read(content);
    var hashes = ContentHashing.Compute(ContentLoader.Load(files));
    var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    File.WriteAllBytes(Path.Combine("src", "Core", "Content", "ContentHashes.g.cs"),
        utf8.GetBytes(ContentHashesWriter.Write(hashes)));
    Console.WriteLine(
        $"Wrote ContentHashes.g.cs: manifest {hashes.Manifest}, display: {hashes.Display}, genContent: {hashes.GenContent}.");
    return 0;
}

if (args is ["stream-handles"])
{
    var root = FindRepoRoot();
    var set = ContentLoader.Load(ContentDirectory.Read(Path.Combine(root, "content")));
    var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    File.WriteAllBytes(Path.Combine(root, "src", "Core", "Random", "StreamHandles.g.cs"),
        utf8.GetBytes(StreamHandlesWriter.Write(set)));
    Console.WriteLine($"Wrote StreamHandles.g.cs from {set.All<Crossing.Core.StreamRow>().Length} stream rows.");
    return 0;
}

if (args.Length > 0)
{
    Console.Error.WriteLine(
        $"Unknown command: {string.Join(' ', args)}. Commands: name-list, content-hashes, stream-handles.");
    return 1;
}

Console.WriteLine("Crossing.Sim: no simulations yet.");
return 0;

static string FindRepoRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Crossing.sln")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Crossing.sln not found above " + Directory.GetCurrentDirectory());
}