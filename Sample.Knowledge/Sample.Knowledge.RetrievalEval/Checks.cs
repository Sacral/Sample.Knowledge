using Sample.Knowledge.Core;
using System.Text.Json;

static class Checks
{
    static int passed;
    static void Check(bool ok, string label)
    {
        if (!ok) { Console.WriteLine("FAIL " + label); Environment.ExitCode = 1; return; }
        passed++;
        Console.WriteLine("OK " + label);
    }

    public static async Task Run(Catalog catalog)
    {
        var j = PrintShop.Order("INK-42");
        Check(PrintShop.Holds(j).SequenceEqual(["PROOF_REVISION"]), "revision mismatch");
        Check(PrintShop.PreviewApproval(j.Id) is { ReadyTiles: 11, Decision: "READY" } &&
            PrintShop.PlanSheet(j.Run) is { ReadyTiles: 8, Decision: "POOLING" }, "pure preview");
        Check(PrintShop.PlanSheet("WAVE-B") is { ReadyTiles: 12, Sheets: 1, BlankTiles: 0, HeldTiles: 2 }, "full sheet");
        Check(PrintShop.PlanSheet("WAVE-C") is { Sheets: 2, BlankTiles: 11, Decision: "NO_PAPER" }, "shortage");
        Check(PrintShop.PlanSheet(j.Run, [j with { Approved = 3, Tiles = 9 }]).Decision == "READY", "threshold");
        Check(PrintShop.PlanParcel("BAG-1") is { Decision: "WAIT_ALL", Sleeves: ["INK-44"] }, "cross-run parcel");
        var parcelData = JsonSerializer.SerializeToElement(PrintShop.PlanParcel("BAG-1"), Catalog.Json);
        Check(parcelData.TryGetProperty("parcelTiles", out var tiles) && tiles.GetInt32() == 13 &&
            parcelData.GetProperty("tilesPerMailer").GetInt32() == 20 && parcelData.GetProperty("mailers").GetInt32() == 1 &&
            parcelData.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetString()).SequenceEqual(["INK-41", "INK-44"]),
            "parcel trace distinguishes its own items from all production runs");
        Check(PrintShop.PlanParcel("BAG-4").Decision == "CAN_SCHEDULE", "scheduled");
        Check(PrintShop.DryMinutes(j) == 45 && PrintShop.DryMinutes(PrintShop.Order("INK-41")) == 15, "drying");
        Check(catalog.Impact("打樣").SequenceEqual(["finish", "help", "packing", "press", "studio"]), "transitive impact");
        Check(catalog.Docs.Single(d => d.Meta.Id == "proof").Tags.Contains("press"), "catalog + metadata");
        var table = "| a | b |\n|---|---|\n" + string.Join('\n', Enumerable.Repeat("| hello | 123 |", 10));
        var parts = Chunker.Split(table, 60).ToArray();
        Check(parts.Length > 1 && parts.All(t => t.Body.StartsWith("| a | b |\n|---|---|")), "repeat headers");
        var search = new DocumentSearchService(catalog);
        var history = await search.SearchAsync("拼版開印門檻", new(), 20);
        Check(history.Hits.All(h => h.Source.Meta.State != "Historical"), "default exclusion");
        Check(history.Hits.Take(3).Select(h => h.Source.Meta.Id).Distinct().Count() == 3, "diverse front");
        var fake = new TestStore();
        var literal = await new DocumentSearchService(catalog, fake).SearchAsync("PlanSheet", new());
        Check(literal is { TopScore: null, Band: "TextOnly", Hits: [{ IdentifierMatch: true }, ..] }, "keyword cannot inflate confidence");

        var ambiguous = await search.SearchAsync("拼版開印門檻", new(IncludeHistory: true), 20);
        var multi = await search.SearchAsync("WAVE-A 試算後有幾格，最少幾格才開印？", new(), 5);
        Check(multi.Hits.Select(h => h.Source.Key).ToHashSet().IsSupersetOf(["pool:0", "pool:1"]) &&
            multi.Hits.DistinctBy(h => h.Source.Key).Count() == multi.Hits.Length, "backfill distinct passages from one source");
        var general = await search.SearchAsync("校樣", new(Component: "打樣"));
        var specific = await search.SearchAsync("校樣", new(Project: "Lagoon", Component: "打樣"));
        Check(general.Hits[0].Source.Meta.Id == "proof" && specific.Hits[0].Source.Meta.Id == "proof-guide",
            "authority prefers applicable current rules unless investigating a project");
        Check(ambiguous.Hits.Take(3).DistinctBy(h => h.Source.Meta.Id).Count() == 3, "diversity with history");
        fake.Scores = new() { ["pool:0"] = .31 };
        var weak = await new DocumentSearchService(catalog, fake).SearchAsync("拼版開印門檻", new());
        Check(weak.Band == "Agreement" && weak.LowConfidence && weak.TopScore == .31, "weak agreement still needs verification");
        fake.Scores.Clear();
        var unknown = await new DocumentSearchService(catalog, fake).SearchAsync("火星氣壓", new());
        Check(unknown.Hits.Length == 0 && unknown.Band == "NoMatch", "unrelated query has no evidence");
        var proposal = await search.SearchAsync("展會快印", new(Project: "Festival"));
        Check(proposal.Hits.Length > 0 && proposal.Band == "ReferenceOnly", "proposal cannot substantiate current rules");
        var poolKey = catalog.Docs.Single(x => x.Meta.Id == "pool").Sections[0].Key;
        var altKey = catalog.Docs.Single(x => x.Meta.Id == "dispatch").Sections[0].Key;
        fake.Scores = new() { [poolKey] = .01, [altKey] = .99 };
        var firstRun = await new DocumentSearchService(catalog, fake).SearchAsync("拼版開印門檻", new());
        fake.Scores[poolKey] = .98;
        var compressed = await new DocumentSearchService(catalog, fake).SearchAsync("拼版開印門檻", new());
        Check(firstRun.Hits.First().Source.Meta.Id == "pool" &&
            firstRun.Hits.Select(x => x.Source.Key).SequenceEqual(compressed.Hits.Select(x => x.Source.Key)),
            "fusion uses rank, not the magnitude of cosine scores");
        Check(firstRun is { ScoreBand: "Weak", EvidenceScore: .01, TopScore: .99, LowConfidence: true }
            && compressed is { ScoreBand: "Strong", LowConfidence: true }, "first passage score separated from maximum and rank disagreement");
        foreach (var (score, label) in new[] { (.599, "Weak"), (.60, "Moderate"), (.70, "Strong") })
        {
            var bounded = await new DocumentSearchService(catalog, new TestStore { Scores = new() { [poolKey] = score } })
                .SearchAsync("拼版開印門檻", new());
            Check(bounded.ScoreBand == label && bounded.LowConfidence == (score < .60), "score boundary " + label);
        }
        Check(general is { ScoreBand: "Unavailable", EvidenceScore: null } &&
            specific.Hits.All(h => h.AuthorityAdjustment == 0) && ambiguous.Hits.All(h => h.AuthorityAdjustment == 0) &&
            general.Hits.All(h => h.AuthorityAdjustment <= .40), "authority scope and no fabricated cosine");
        var one = await search.SearchAsync("校樣", new(Component: "打樣"), 0);
        Check(one.Hits.Length == 1 && one.UniqueDocuments == 1, "front respects clamped topK");
        var tied = new TestStore { Scores = new() { ["revision:1"] = .80, ["revision:0"] = .78 } };
        var lookup = await new DocumentSearchService(catalog, tied).SearchAsync("換圖後的稿件版本", new());
        Check(lookup.Hits[0].Source.Key == "revision:0", "literal title tie preserves lexical order");
        var offTopic = await new DocumentSearchService(catalog, fake).SearchAsync("火星氣壓", new());
        Check(offTopic.Band == "SemanticOnly" && offTopic.LowConfidence, "no lexical support even for high vector scores");
        var temp = Directory.CreateTempSubdirectory("tide-check-");
        try
        {
            string root = Path.Combine(temp.FullName, "source"), state = Path.Combine(temp.FullName, "index");
            foreach (var file in Directory.EnumerateFiles(catalog.Root, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(root, Path.GetRelativePath(catalog.Root, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            var runner = new IngestionRunner(state, fake);
            var cold = await runner.RunAsync(new Catalog(root));
            var warm = await runner.RunAsync(new Catalog(root));
            Check(cold.Embedded > 0 && warm.Changed == 0 && warm.Embedded == 0, "warm no-op");
            var cache = Path.Combine(state, "inputs-v1");
            var example = Directory.EnumerateFiles(cache, "*.json").First();
            var sample = Path.Combine(root, "current", "pool.md");
            var initialText = File.ReadAllText(sample);
            File.WriteAllText(sample, initialText.Replace("原本 5 加", "起初 5 加"));
            var edited = await runner.RunAsync(new Catalog(root));
            Check(edited.Embedded == 1 && edited.Reused == cold.Embedded - 1, "one changed passage costs one embedding");
            File.WriteAllText(sample, initialText);
            Check((await runner.RunAsync(new Catalog(root))).Embedded == 0, "revert reuses exact inputs");
            File.WriteAllText(example, "{");
            Check((await runner.RunAsync(new Catalog(root), rebuild: true)).Embedded == 1, "damaged entry isolated");
            var tamper = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(example))!;
            tamper["values"]![0] = -17;
            File.WriteAllText(example, tamper.ToJsonString());
            Check((await runner.RunAsync(new Catalog(root), rebuild: true)).Embedded == 1, "checksum catches wrong values");
            fake.ModelKey = "new-revision";
            Check((await runner.RunAsync(new Catalog(root))).Embedded == cold.Embedded, "model revision isolates cache");
            fake.ModelKey = "deterministic-test";
            Check((await runner.RunAsync(new Catalog(root))).Embedded == 0, "model rollback reuses only matching cache");
            var retryState = Path.Combine(temp.FullName, "retry");
            var retryStore = new TestStore { FailBatch = 2 };
            var replay = new IngestionRunner(retryState, retryStore);
            bool interrupted = false;
            try { await replay.RunAsync(new Catalog(root)); }
            catch (IOException e) when (e.Message == "batch") { interrupted = true; }
            Check(interrupted && Edition.Read(retryState) == null, "partial embedding never publishes");
            Check((await replay.RunAsync(new Catalog(root))).Embedded == cold.Embedded - 2, "resume from successful batch");

            // Changing only the diagram must refresh the publication without recomputing its text.
            var flowPath = Path.Combine(root, "assets", "print-flow.png");
            var alternate = Path.Combine(root, "assets", "sheet-plan.png");
            if (!File.Exists(flowPath) || !File.Exists(alternate))
                Check(false, "published image fixtures are missing");
            else
            {
                var original = File.ReadAllBytes(flowPath);
                var initial = new Catalog(root);
                var first = initial.Docs.Single(d => d.Meta.Id == "pool").Sections
                    .Single(s => s.Heading.Contains("印製過程")).Images.Single();
                var directory = Path.Combine(state, "images");
                var reader = new ImageReader(initial, state, directory, fake.ModelKey);
                Check(reader.Get(first.ImageId, new()).Bytes.SequenceEqual(original), "independent PNG copy");
                bool Denies(Action action)
                {
                    try { action(); return false; }
                    catch (InvalidDataException) { return true; }
                }
                var copy = Path.Combine(directory, first.Sha256 + ".png");
                File.WriteAllBytes(copy, File.ReadAllBytes(alternate));
                Check(Denies(() => reader.Get(first.ImageId, new())), "damaged image cannot be served");
                var repair = await runner.RunAsync(initial);
                Check(repair.Embedded == 0 && reader.Get(first.ImageId, new()).Bytes.SequenceEqual(original),
                    "warm sync repairs a changed object");
                File.Delete(copy);
                await runner.RunAsync(initial);
                Check(File.Exists(copy), "warm sync restores a missing object");
                File.Copy(alternate, flowPath, true);
                var swapped = await runner.RunAsync(new Catalog(root));
                Check(swapped is { Published: true, Changed: 1, Embedded: 0 }, "image-only change with cached text");
                var newer = new Catalog(root);
                var updated = new ImageReader(newer, state, directory, fake.ModelKey);
                Check(Denies(() => updated.Get(first.ImageId, new())) && Denies(() => reader.Get(first.ImageId, new())),
                    "previous image ID and out-of-date reader rejected");
                Check(newer.Docs.Single(d => d.Meta.Id == "pool").Sections.SelectMany(s => s.Images)
                    .Any(r => updated.Get(r.ImageId, new()).Source.Heading.Contains("印製過程")), "replacement is readable");
                var docPath = Path.Combine(root, "current", "pool.md");
                var article = File.ReadAllText(docPath);
                string pointer = File.ReadAllText(Path.Combine(state, "active.json"));
                File.WriteAllText(docPath, article.Replace("../assets/print-flow.png", "../assets/../print-flow.png"));
                Check(Denies(() => new Catalog(root)), "disallow nested and traversing paths");
                File.WriteAllText(docPath, article.Replace("Current", "Historical"));
                Check(!new Catalog(root).Docs.Single(d => d.Meta.Id == "pool").Sections.Any(s => s.Images.Length != 0),
                    "historical sections cannot publish image IDs");
                File.WriteAllText(docPath, article);
                File.WriteAllText(flowPath, "not a PNG");
                Check(Denies(() => new Catalog(root)) && File.ReadAllText(Path.Combine(state, "active.json")) == pointer,
                    "invalid source image cannot replace publication");
                File.WriteAllBytes(flowPath, original);
                await runner.RunAsync(new Catalog(root));
            }
            var components = catalog.Components.Select(c => c.Id == "packing" ?
                c with { Sources = [.. c.Sources, "dry"] } : c).ToArray();
            File.WriteAllText(Path.Combine(root, "_catalog.json"), JsonSerializer.Serialize(components, Catalog.Json));
            var retag = await runner.RunAsync(new Catalog(root));
            Check(retag is { Changed: 1, Embedded: 0, Reused: > 0 }, "catalog delta without embedding");
            File.AppendAllText(Path.Combine(root, "current", "pool.md"), "\n## 新節\n新增一小段。\n");
            string lastGood = File.Exists(Path.Combine(state, "active.json")) ? File.ReadAllText(Path.Combine(state, "active.json")) : "";
            fake.FailOnce = true;
            try { await runner.RunAsync(new Catalog(root)); }
            catch (IOException e) when (e.Message == "simulated") { }
            Check(File.Exists(Path.Combine(state, "active.json")) && File.ReadAllText(Path.Combine(state, "active.json")) == lastGood,
                "failed upload leaves the last verified edition published");
            var restored = await runner.RunAsync(new Catalog(root));
            Check(restored.Embedded == 0 && File.Exists(Path.Combine(state, "active.json")) && File.ReadAllText(Path.Combine(state, "active.json")) != lastGood, "retry publishes after verification and reuses embeddings");
            File.AppendAllText(Path.Combine(root, "current", "proof.md"), "\n## 補充\n新增校樣段落。\n");
            lastGood = File.Exists(Path.Combine(state, "active.json")) ? File.ReadAllText(Path.Combine(state, "active.json")) : "";
            fake.Truncated = true;
            bool refused = false;
            try { await runner.RunAsync(new Catalog(root)); }
            catch (InvalidDataException) { refused = true; }
            Check(refused && File.ReadAllText(Path.Combine(state, "active.json")) == lastGood, "incomplete edition never replaces active data");
            fake.Truncated = false;
            Directory.Move(Path.Combine(root, "history"), Path.Combine(root, "renamed"));
            var moved = await runner.RunAsync(new Catalog(root));
            Check(moved.Changed >= 1, "moving a document with stable ID is safe");
            var componentsNow = components.Select(c => c with { Sources = c.Sources.Where(id => id != "trial").ToArray() });
            File.WriteAllText(Path.Combine(root, "_catalog.json"), JsonSerializer.Serialize(componentsNow, Catalog.Json));
            File.Delete(Path.Combine(root, "proposals", "trial.md"));
            bool guarded = false;
            try { await runner.RunAsync(new Catalog(root)); }
            catch (InvalidDataException) { guarded = true; }
            Check(guarded, "removing even a single ID requires explicit review");
            Console.WriteLine($"cold={cold.Embedded} warm={warm.Embedded} retag={retag.Embedded} retry={restored.Embedded} (test double)");
        }
        finally { temp.Delete(true); }
        Console.WriteLine($"{passed} checks passed.");
    }
}

sealed class TestStore : IVectorStore
{
    public bool Truncated { get; set; }
    public Dictionary<string, double> Scores { get; set; } = new();
    public bool FailOnce;
    public int Dimension => 2;
    public string ModelKey { get; set; } = "deterministic-test";
    readonly Dictionary<string, int> counts = new();
    public Task CreateAsync(string name, CancellationToken ct)
    {
        counts.Add(name, 0);
        return Task.CompletedTask;
    }
    public Task<int> CountAsync(string name, CancellationToken ct) =>
        Task.FromResult(counts[name] - (Truncated ? 1 : 0));
    public int FailBatch { get; init; }
    int batches;
    public Task<float[][]> EmbedAsync(string[] texts, CancellationToken ct)
    {
        if (++batches == FailBatch) throw new IOException("batch");
        return Task.FromResult(texts.Select(s => new float[] { s.Length, 1 }).ToArray());
    }
    public Task UpsertAsync(string collection, Article doc, float[][] vectors, CancellationToken ct)
    {
        counts[collection] += vectors.Length;
        if (FailOnce) { FailOnce = false; throw new IOException("simulated"); }
        return Task.CompletedTask;
    }
    public Task<Dictionary<string, double>> SearchAsync(string text, Scope scope, int limit, CancellationToken ct)
        => Task.FromResult(Scores);
}
