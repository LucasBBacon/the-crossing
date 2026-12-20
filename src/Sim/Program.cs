using System.Text;
using Crossing.Core.Content;
using Crossing.Sim.Tools;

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
    var files = Directory.EnumerateFiles(content, "*.json", SearchOption.AllDirectories)
        .Select(path => new ContentFile(Path.GetRelativePath(content, path).Replace('\\', '/'), File.ReadAllText(path)))
        .OrderBy(f => f.Name, StringComparer.Ordinal)
        .ToArray();
    var hashes = ContentHashing.Compute(ContentLoader.Load(files));
    var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);
    File.WriteAllBytes(Path.Combine("src", "Core", "Content", "ContentHashes.g.cs"),
        utf8.GetBytes(ContentHashesWriter.Write(hashes)));
    Console.WriteLine(
        $"Wrote ContentHashes.g.cs: manifest {hashes.Manifest}, display: {hashes.Display}, genContent: {hashes.GenContent}.");
    return 0;
}

if (args.Length > 0)
{
    Console.Error.WriteLine($"Unknown command: {string.Join(' ', args)}. Commands: name-list.");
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