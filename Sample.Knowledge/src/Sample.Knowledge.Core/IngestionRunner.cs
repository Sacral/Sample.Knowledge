using System.Text.Json;

namespace Sample.Knowledge.Core;

public record Edition(string Model, string Revision, string Collection, Dictionary<string,string> Documents)
{
    public static Edition? Read(string state)
    {
        string file = Path.Combine(state, "active.json");
        return File.Exists(file) ? JsonSerializer.Deserialize<Edition>(File.ReadAllText(file), Catalog.Json)
            ?? throw new InvalidDataException("Invalid edition.") : null;
    }
}

public record RunStats(int Changed, int Unchanged, int Removed, int Embedded, int Reused, bool Published);

public sealed class IngestionRunner(string state, IVectorStore store, string? imageDirectory = null)
{
    public static string StatePath => Path.GetFullPath(Environment.GetEnvironmentVariable("SHOP_STATE") ?? ".state");

    static void Commit<T>(string path, T data)
    {
        File.WriteAllText(path + ".next", JsonSerializer.Serialize(data, Catalog.Json));
        File.Move(path + ".next", path, true);
    }

    sealed record Entry(string Key, float[] Values, string Checksum);

    static string Checksum(string key, float[] values) =>
        Catalog.Hash(JsonSerializer.Serialize(new { key, values }));

    bool Valid(float[]? values) => values is { Length: > 0 } && values.Length == store.Dimension
        && values.All(float.IsFinite) && values.Any(v => v != 0);

    float[]? ReadEntry(string path, string key)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var entry = JsonSerializer.Deserialize<Entry>(File.ReadAllText(path), Catalog.Json);
            if (entry != null && entry.Key == key && Valid(entry.Values)
                && entry.Checksum == Checksum(key, entry.Values)) return entry.Values;
        }
        catch (JsonException) { /* A malformed entry is a miss, not a failed publication. */ }
        return null;
    }

    // Cache the actual embedding inputs, independent of paths, section keys or publication status.
    async Task<(Dictionary<string, float[]> Rows, int Embedded)> ResolveAsync(Catalog catalog, CancellationToken ct)
    {
        var directory = Directory.CreateDirectory(Path.Combine(state, "inputs-v1")).FullName;
        var rows = new Dictionary<string, float[]>(StringComparer.Ordinal);
        var missing = new List<(string Input, string Key, string Path)>();
        foreach (var input in catalog.Docs.SelectMany(d => d.Sections).Select(s => s.Input).Distinct(StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            var key = Catalog.Hash(JsonSerializer.Serialize(new { store.ModelKey, store.Dimension, input }));
            var path = Path.Combine(directory, key + ".json");
            if (ReadEntry(path, key) is { } row) rows.Add(input, row);
            else missing.Add((input, key, path));
        }

        // Match the CPU profile's two-request inference batches and leave capacity for live queries.
        foreach (var batch in missing.Chunk(2))
        {
            ct.ThrowIfCancellationRequested();
            var fresh = await store.EmbedAsync(batch.Select(x => x.Input).ToArray(), ct);
            if (fresh.Length != batch.Length || fresh.Any(v => !Valid(v)))
                throw new InvalidDataException("Incomplete or invalid embedding batch.");
            for (int i = 0; i < batch.Length; i++)
            {
                var (input, key, path) = batch[i];
                Commit(path, new Entry(key, fresh[i], Checksum(key, fresh[i])));
                rows.Add(input, fresh[i]);
            }
        }
        return (rows, missing.Count);
    }

    public async Task<RunStats> RunAsync(Catalog catalog, bool allowRemoval = false,
        bool rebuild = false, CancellationToken ct = default)
    {
        Directory.CreateDirectory(state);
        using var writer = File.Open(Path.Combine(state, "writer.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var previous = Edition.Read(state);
        var before = previous?.Documents ?? new Dictionary<string,string>();
        var current = catalog.Docs.ToDictionary(d => d.Meta.Id, d => d.Digest);
        var removed = before.Keys.Except(current.Keys).ToArray();
        if (removed.Length > 0 && !allowRemoval)
            throw new InvalidDataException("Review removed IDs before --allow-removal: " + string.Join(", ", removed));

        catalog.Figures.Publish(imageDirectory ?? Path.Combine(state, "images"));
        int changed = current.Count(p => before.GetValueOrDefault(p.Key) != p.Value);
        int count = catalog.Docs.Sum(d => d.Sections.Length);
        if (!rebuild && previous != null && previous.Model == store.ModelKey && previous.Revision == catalog.Revision
            && await store.CountAsync(previous.Collection, ct) == count)
            return new(0, current.Count, 0, 0, 0, false);

        // Immutable collections: the reader only sees the new name after validation.
        var next = new Edition(store.ModelKey, catalog.Revision, "tideprint_" + Guid.NewGuid().ToString("N"), current);
        var (rows, embedded) = await ResolveAsync(catalog, ct);
        await store.CreateAsync(next.Collection, ct);
        foreach (var doc in catalog.Docs)
            await store.UpsertAsync(next.Collection, doc, doc.Sections.Select(s => rows[s.Input]).ToArray(), ct);
        if (await store.CountAsync(next.Collection, ct) != count)
            throw new InvalidDataException("Incomplete edition. Previous publication retained.");
        ct.ThrowIfCancellationRequested();
        Commit(Path.Combine(state, "active.json"), next);
        return new(changed, current.Count - changed, removed.Length, embedded, count - embedded, true);
    }
}
