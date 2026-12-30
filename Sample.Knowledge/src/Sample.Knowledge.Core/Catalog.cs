using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sample.Knowledge.Core;

public record Component(string Id, string Title, string[] Aliases, string[] Sources,
    string[] DependsOn, string[] Reads, string[] Writes, string[] Methods, string Owner);
public record Header(string Id, string Title, string State, DateOnly Date, string Component,
    string Project, string Platform, string? Supersedes = null, string? Image = null);
public record Section(string Key, Header Meta, string Path, string[] Tags, string Heading, string Text)
{
    public ImageReference[] Images { get; init; } = [];
    // Keep volatile metadata out of the embedding key.
    public string Input => $"{Meta.Title} / {Heading}\n{Text}";
}
public record Article(string Path, Header Meta, string[] Tags, Section[] Sections)
{
    public string Digest => Catalog.Hash(JsonSerializer.Serialize(Sections));
}

public sealed class Catalog
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static readonly string[] States = ["Discussion", "Historical", "Planned", "Released", "Current"];
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public Component[] Components { get; }
    public Article[] Docs { get; }
    public FigureLibrary Figures { get; }
    public string Root { get; }
    public string Revision => Hash(string.Join('|', Docs.Select(d => d.Digest)));
    public static string FindRoot()
    {
        if (Environment.GetEnvironmentVariable("SHOP_DOCS") is { Length: > 0 } path)
            return Path.GetFullPath(path);
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "sample文件");
            if (File.Exists(Path.Combine(candidate, "_catalog.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("Set SHOP_DOCS to the published knowledge directory.");
    }

    public Catalog(string root)
    {
        Root = root;
        Figures = new FigureLibrary(root);
        Components = JsonSerializer.Deserialize<Component[]>(File.ReadAllText(Path.Combine(root, "_catalog.json")), Json)!;
        var ids = Components.Select(c => c.Id).ToHashSet();
        if (ids.Count != Components.Length || ids.Count == 0 ||
            Components.SelectMany(c => c.DependsOn).Any(id => !ids.Contains(id)))
            throw new InvalidDataException("Invalid component graph.");
        foreach (var c in Components)
            foreach (var term in c.Aliases.Append(c.Title).Append(c.Id)) Resolve(term);

        var paths = Directory.EnumerateFiles(root, "*.md", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Where(f => Path.GetFileName(f) != "README.md").Order(StringComparer.Ordinal).ToArray();
        Docs = paths.Select(Read).ToArray();
        var keys = Docs.Select(d => d.Meta.Id).ToHashSet();
        if (keys.Count == 0 || keys.Count != Docs.Length ||
            Components.SelectMany(c => c.Sources).Any(s => !keys.Contains(s)) ||
            Docs.Any(d => d.Meta.Supersedes is string id && (!keys.Contains(id) || id == d.Meta.Id)))
            throw new InvalidDataException("Missing source, duplicate id or broken supersedes link.");
    }

    Article Read(string file)
    {
        var path = Path.GetRelativePath(Root, file).Replace('\\', '/');
        var parts = File.ReadAllText(file).ReplaceLineEndings("\n").Split('\n', 4);
        if (parts.Length != 4 || parts[0] != "---" || parts[2] != "---")
            throw new InvalidDataException($"Invalid header in {path}");
        var meta = JsonSerializer.Deserialize<Header>(parts[1], Json)!;
        if (!States.Contains(meta.State) || !Regex.IsMatch(meta.Id, "^[a-z0-9-]+$") ||
            !Components.Any(c => c.Id == meta.Component) || meta.Date == default ||
            new[] { meta.Project, meta.Platform, meta.Title }.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException(path);
        if (meta.Image != null && (!Regex.IsMatch(meta.Image, @"^assets/[a-z0-9-]+\.svg$") ||
            !File.Exists(Path.Combine(Root, meta.Image)))) throw new InvalidDataException(path);
        var tags = Components.Where(c => c.Sources.Contains(meta.Id)).Select(c => c.Id)
            .Append(meta.Component).Distinct().Order(StringComparer.Ordinal).ToArray();
        var sections = Chunker.Split(parts[3]).Select((part, i) =>
            new Section($"{meta.Id}:{i}", meta, path, tags, part.Heading, part.Body)).Select(Figures.Attach).ToArray();
        if (sections.Length == 0) throw new InvalidDataException($"Empty document: {path}");
        return new(path, meta, tags, sections);
    }

    public Component Resolve(string alias) => Components.Single(c =>
        c.Aliases.Append(c.Id).Append(c.Title).Contains(alias, StringComparer.OrdinalIgnoreCase));

    public string[] Impact(string alias)
    {
        var visited = new HashSet<string> { Resolve(alias).Id };
        var pending = new Queue<string>(visited);
        while (pending.TryDequeue(out var current))
            foreach (var c in Components.Where(c => c.DependsOn.Contains(current)))
                if (visited.Add(c.Id)) pending.Enqueue(c.Id);
        return visited.Order().ToArray();
    }

    public object Lineage(string entity) => Components.Select(c => new
    {
        c.Id,
        read = c.Reads.Contains(entity),
        write = c.Writes.Contains(entity),
        method = c.Methods.Contains(entity),
        c.Sources
    }).Where(x => x.read || x.write || x.method).ToArray();
}

public static class Chunker
{
    // Headings, lists and table rows stay traceable to their source.
    public static IEnumerable<(string Heading, string Body)> Split(string body, int limit = 480)
    {
        string heading = "摘要", text = "", header = "";
        foreach (string line in body.Split('\n'))
        {
            if (line.StartsWith('#'))
            {
                if (text.Length > 0) yield return (heading, text.TrimEnd());
                heading = line.TrimStart('#', ' ');
                text = header = "";
                continue;
            }
            if (string.IsNullOrWhiteSpace(line)) { header = ""; continue; }
            bool table = line.StartsWith('|');
            if (!table) header = "";
            if (table && header == "" && text.Length > 0)
            {
                yield return (heading, text.TrimEnd());
                text = "";
            }
            if (line.Length > limit || (table && header.Length + line.Length > limit))
                throw new InvalidDataException($"Split this long row or paragraph under {heading}");
            if (text.Length + line.Length > limit)
            {
                yield return (heading, text.TrimEnd());
                text = header;
            }
            if (table && (header == "" || Regex.IsMatch(line, @"^\|[ :|-]+\|$"))) header += line + "\n";
            text += line + "\n";
        }
        if (text.Length > 0) yield return (heading, text.TrimEnd());
    }
}
