using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Sample.Knowledge.Core;

public interface IVectorStore
{
    string ModelKey { get; }
    int Dimension { get; }
    Task<float[][]> EmbedAsync(string[] texts, CancellationToken ct);
    Task CreateAsync(string name, CancellationToken ct);
    Task<int> CountAsync(string name, CancellationToken ct);
    Task UpsertAsync(string collection, Article doc, float[][] vectors, CancellationToken ct);
    Task<Dictionary<string, double>> SearchAsync(string text, Scope scope, int limit, CancellationToken ct);
}

public sealed class VectorStore : IVectorStore, IDisposable
{
    readonly HttpClient tei = new() { BaseAddress = new Uri(Env("TEI_URL", "http://127.0.0.1:8081/")) };
    readonly HttpClient db = new() { BaseAddress = new Uri(Env("QDRANT_URL", "http://127.0.0.1:6333/")) };
    static string Env(string key, string fallback) => Environment.GetEnvironmentVariable(key) ?? fallback;
    public static bool Enabled => Env("SHOP_MODE", "local") == "vector";
    public string ModelKey { get; } = Env("SHOP_MODEL", "BAAI/bge-m3@demo") + ":" + Env("SHOP_DIM", "1024");
    public int Dimension => dim;
    readonly int dim = int.Parse(Env("SHOP_DIM", "1024"));
    static string Route(string name) => "collections/" + Uri.EscapeDataString(name);
    readonly string state;
    readonly string expected;
    readonly Dictionary<string, ImageReference[]> references;

    public VectorStore(Catalog catalog, string stateDirectory)
    {
        state = stateDirectory;
        expected = catalog.Revision;
        references = catalog.Docs.SelectMany(d => d.Sections).ToDictionary(s => s.Key, s => s.Images);
        if (Env("QDRANT_API_KEY", "") is { Length: > 0 } key)
            db.DefaultRequestHeaders.Add("api-key", key);
    }
    public void Dispose() { db.Dispose(); tei.Dispose(); }

    public async Task<float[][]> EmbedAsync(string[] texts, CancellationToken ct)
    {
        using var response = await tei.PostAsJsonAsync("embed", new { inputs = texts, truncate = false }, ct);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<float[][]>(ct) ?? [];
        if (data.Length != texts.Length || data.Any(v => v.Length != dim || !v.All(float.IsFinite)))
            throw new InvalidDataException("Unexpected embedding count or dimension.");
        return data;
    }

    public async Task CreateAsync(string name, CancellationToken ct)
    {
        using var result = await db.PutAsJsonAsync(Route(name), new { vectors = new { size = dim, distance = "Cosine" } }, ct);
        result.EnsureSuccessStatusCode();
    }

    public async Task<int> CountAsync(string name, CancellationToken ct)
    {
        using var response = await db.PostAsJsonAsync(Route(name) + "/points/count", new { exact = true }, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return -1;
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        return json.RootElement.GetProperty("result").GetProperty("count").GetInt32();
    }

    public async Task UpsertAsync(string collection, Article doc, float[][] vectors, CancellationToken ct)
    {
        var points = doc.Sections.Select((s, i) => new
        {
            id = Guid.ParseExact(Catalog.Hash(s.Key)[..32], "N"),
            vector = vectors[i],
            payload = new
            {
                s.Key,
                document = s.Meta.Id,
                s.Meta.State,
                s.Meta.Platform,
                s.Meta.Project,
                s.Tags,
                s.Images
            }
        });
        using var result = await db.PutAsJsonAsync(Route(collection) + "/points?wait=true", new { points }, ct);
        result.EnsureSuccessStatusCode();
    }

    static object Eq(string key, string value) => new { key, match = new { value } };
    string Published()
    {
        var release = Edition.Read(state);
        if (release?.Model != ModelKey || release.Revision != expected)
            throw new InvalidOperationException("No matching edition. Publish the source and restart the reader.");
        return release.Collection;
    }

    public async Task<Dictionary<string, double>> SearchAsync(string text, Scope scope, int limit, CancellationToken ct)
    {
        var collection = Published();
        List<object> must = [], excluded = [];
        if (scope.Project != null) must.Add(Eq("project", scope.Project));
        if (scope.Platform != null) must.Add(Eq("platform", scope.Platform));
        if (scope.Component != null) must.Add(Eq("tags", scope.Component));
        if (!scope.IncludeHistory) excluded.Add(new { key = "state", match = new { any = new[] { "Discussion", "Historical" } } });
        var request = new
        {
            query = (await EmbedAsync([text], ct))[0],
            limit,
            filter = new { must, must_not = excluded },
            with_payload = true
        };
        using var response = await db.PostAsJsonAsync(Route(collection) + "/points/query", request, ct);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(ct));
        var scores = new Dictionary<string, double>();
        foreach (var point in json.RootElement.GetProperty("result").GetProperty("points").EnumerateArray())
        {
            var payload = point.GetProperty("payload");
            var key = payload.GetProperty("key").GetString()!;
            if (!references.TryGetValue(key, out var expectedImages) ||
                !payload.TryGetProperty("images", out var raw) ||
                !(raw.Deserialize<ImageReference[]>(Catalog.Json) ?? []).SequenceEqual(expectedImages))
                throw new InvalidDataException("Image references differ from the current source.");
            scores.Add(key, point.GetProperty("score").GetDouble());
        }
        return scores;
    }
}
