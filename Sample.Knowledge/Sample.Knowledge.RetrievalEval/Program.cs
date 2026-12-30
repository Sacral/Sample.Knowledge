using Sample.Knowledge.Core;
using System.Text.Json;

var catalog = new Catalog(Catalog.FindRoot());
if (args.Contains("--checks"))
{
    await Checks.Run(catalog);
    return;
}
using var store = VectorStore.Enabled ? new VectorStore(catalog, IngestionRunner.StatePath) : null;
var search = new DocumentSearchService(catalog, store);
if (args.Contains("--compare"))
{
    await Comparison.Run(search, catalog, args.Contains("--verbose"));
    return;
}
if (args.Contains("--vector-contract"))
{
    if (store is null) throw new Exception("Vector mode required");
    var section = catalog.Docs.Single(d => d.Meta.Id == "pool").Sections[0];
    var exact = await search.SearchAsync(section.Input, new Scope(Component: "併印"));
    var history = await search.SearchAsync("浮標", new Scope(Project: "Buoy", IncludeHistory: true));
    var hidden = await search.SearchAsync("浮標", new Scope(Project: "Buoy"));
    if (exact.Hits.First().Source.Key != section.Key || exact.TopScore is null or < .999 ||
        history.Hits.First().Source.Meta.Id != "pool-v1" || hidden.Hits.Length > 0)
        throw new Exception("Vector contract failure");
    Console.WriteLine("Vector roundtrip, component alias and historical filters passed.");
    return;
}
var tests = JsonSerializer.Deserialize<Golden[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden-set.json")), Catalog.Json)!;
bool denseOnly = args.Contains("--dense-only");
if (denseOnly && store == null) throw new InvalidOperationException("Use the vector profile for --dense-only.");
var source = catalog.Docs.SelectMany(d => d.Sections).ToDictionary(s => s.Key);
int first = 0, found = 0, empty = 0;
foreach (var test in tests)
{
    var scope = new Scope(test.Project, test.Component == null ? null : catalog.Resolve(test.Component).Id,
        test.Platform, test.IncludeHistory);
    string[] ids;
    if (denseOnly)
    {
        var scores = await store!.SearchAsync(test.Query, scope, source.Count, CancellationToken.None);
        ids = scores.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => source[p.Key].Meta.Id).Distinct().Take(3).ToArray();
    }
    else
    {
        var result = await search.SearchAsync(test.Query, scope, 3);
        ids = result.Hits.Select(h => h.Source.Meta.Id).ToArray();
    }
    if (ids.Length == 0 && test.Expected == "") { empty++; continue; }
    if (ids.FirstOrDefault() == test.Expected) first++;
    else Console.WriteLine($"{(ids.Contains(test.Expected) ? "TOP3" : "MISS")}  {test.Query} -> {string.Join(',', ids)}  expected {test.Expected}");
    if (ids.Contains(test.Expected)) found++;
}
int content = tests.Count(t => t.Expected.Length > 0), negative = tests.Length - content;
Console.WriteLine($"Mode={(store == null ? "lexical" : denseOnly ? "dense" : "fusion")}  Top1={first}/{content}  Recall@3={found}/{content}  Empty={empty}/{negative}");
if (empty != negative || (!denseOnly && (found < content || first < .80 * content))) Environment.ExitCode = 1;

record Golden(string Query, string Expected, string? Project = null, string? Component = null,
    string? Platform = null, bool IncludeHistory = false);
