using Sample.Knowledge.Core;
using System.Text.Json;

static class Comparison
{
    record Question(string Query, string? Expected = null, string[]? Keys = null,
        string? Project = null, string? Component = null, string? Platform = null, bool IncludeHistory = false);

    record Observation(Question Test, Result Result)
    {
        public bool Document => Test.Expected is { Length: > 0 };
        public bool Correct => Result.Hits.FirstOrDefault()?.Source.Meta.Id == Test.Expected;
        public bool Complete => Test.Keys!.All(key => Result.Hits.Any(h => h.Source.Key == key));
        public bool Caution => Result.LowConfidence;
    }

    static string Rate(Observation[] rows, Func<Observation, bool> predicate) => $"{rows.Count(predicate)}/{rows.Length}";

    public static async Task Run(DocumentSearchService search, Catalog catalog, bool verbose)
    {
        var profiles = new (string Name, RankingPolicy Policy)[]
        {
            ("original", RankingPolicy.Original),
            ("authority", RankingPolicy.Original with { Authority = true }),
            ("+backfill", new(Guard: false, SemanticTie: false)),
            ("+guard", new(SemanticTie: false)),
            ("+vectorTie", new())
        };
        var observations = profiles.ToDictionary(p => p.Name, _ => new List<Observation>());
        var available = catalog.Docs.SelectMany(d => d.Sections).ToDictionary(s => s.Key);
        foreach (var file in new[] { "golden-set.json", "passage-set.json" })
        {
            var data = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));
            foreach (var q in JsonSerializer.Deserialize<Question[]>(data, Catalog.Json)!)
            {
                var scope = new Scope(q.Project, q.Component == null ? null : catalog.Resolve(q.Component).Id, q.Platform, q.IncludeHistory);
                if ((q.Expected == null) == (q.Keys == null) ||
                    q.Keys?.Any(key => !scope.Allows(available[key])) == true ||
                    (q.Expected is { Length: > 0 } && !available.Values.Any(s => s.Meta.Id == q.Expected && scope.Allows(s))))
                    throw new InvalidDataException($"Invalid label: {q.Query}");
                var results = await search.CompareAsync(q.Query, scope, 5, profiles.Select(p => p.Policy).ToArray());
                foreach (var (profile, result) in profiles.Zip(results))
                {
                    observations[profile.Name].Add(new(q, result));
                    if (verbose) Console.WriteLine($"{profile.Name} {q.Query} [{string.Join(',', result.Hits.Select(h => h.Source.Key))}] {result.Band}/{result.ScoreBand} caution={result.LowConfidence}");
                }
            }
        }

        foreach (var (name, rows) in observations)
        {
            var docs = rows.Where(r => r.Document).ToArray();
            var single = rows.Where(r => r.Test.Keys?.Length == 1).ToArray();
            var multi = rows.Where(r => r.Test.Keys?.Length > 1).ToArray();
            var unknown = rows.Where(r => r.Test.Keys?.Length == 0).ToArray();
            var empty = rows.Where(r => r.Test.Expected == "").ToArray();
            Console.WriteLine($"{name} Doc@1={Rate(docs, r => r.Correct)} Doc@3={Rate(docs, r => r.Result.Hits.Take(3).Any(h => h.Source.Meta.Id == r.Test.Expected))} " +
                $"Empty={Rate(empty, r => r.Result.Hits.Length == 0)} Passage@1={Rate(single, r => r.Result.Hits.FirstOrDefault()?.Source.Key == r.Test.Keys![0])} " +
                $"Passage@5={Rate(single, r => r.Complete)} All@5={Rate(multi, r => r.Complete)} " +
                $"WarnUnknown={Rate(unknown, r => r.Caution)} WarnCorrectDoc={Rate(docs.Where(r => r.Correct).ToArray(), r => r.Caution)}");
        }
    }
}
