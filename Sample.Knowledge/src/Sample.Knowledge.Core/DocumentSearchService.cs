using System.Text.RegularExpressions;

namespace Sample.Knowledge.Core;

public record Scope(string? Project = null, string? Component = null, string? Platform = null, bool IncludeHistory = false)
{
    public bool Allows(Section s) =>
        (IncludeHistory || s.Meta.State is not ("Discussion" or "Historical")) &&
        (Project == null || Project == s.Meta.Project) &&
        (Component == null || s.Tags.Contains(Component)) &&
        (Platform == null || Platform == s.Meta.Platform);
}
public record Hit(Section Source, int? TextRank, int? VectorRank, bool IdentifierMatch,
    double RankScore, double BaseScore, double AuthorityAdjustment, double? VectorScore, double TermCoverage);
public record Result(string Mode, Scope Scope, string Band, bool LowConfidence, double? TopScore,
    string Guidance, Hit[] Hits, string ScoreBand, double? EvidenceScore)
{
    public int UniqueDocuments => Hits.DistinctBy(h => h.Source.Meta.Id).Count();
}

// Only the evaluator selects alternative policies. The MCP client cannot override these.
public record RankingPolicy(bool Authority = true, bool Backfill = true, bool Guard = true, bool SemanticTie = true)
{
    public static readonly RankingPolicy Original = new(false, false, false, false);
}

public sealed partial class DocumentSearchService(Catalog catalog, IVectorStore? vectors = null)
{
    [GeneratedRegex(@"[\u3400-\u9fff]+|[a-zA-Z0-9_-]+")]
    private static partial Regex Words();

    // Reproducible offline baseline. Its scores cannot be calibrated as cosine similarities.
    static HashSet<string> Terms(string input)
    {
        var terms = new HashSet<string>();
        foreach (Match m in Words().Matches(input.ToLowerInvariant()))
        {
            if (m.Value[0] < 0x3400) terms.Add(m.Value);
            else for (int i = 1; i < m.Length; i++) terms.Add(m.Value.Substring(i - 1, 2));
        }
        return terms;
    }

    static Dictionary<string, int> Positions(IOrderedEnumerable<KeyValuePair<string, double>> rows) =>
        rows.ThenBy(p => p.Key, StringComparer.Ordinal)
            .Select((p, i) => (p.Key, Rank: i + 1)).ToDictionary(p => p.Key, p => p.Rank);

    // Reciprocal rank fusion. A missing result has no vote.
    static double Vote(int? rank) => rank is int r ? 1d / (1 + r) : 0;

    public async Task<Result> SearchAsync(string query, Scope scope, int topK = 5, CancellationToken ct = default)
        => (await CompareAsync(query, scope, topK, [new()], ct))[0];

    // One candidate pool per query for paired evaluation, even with a remote embedding service.
    public async Task<Result[]> CompareAsync(string query, Scope scope, int topK,
        RankingPolicy[] policies, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 400)
            throw new ArgumentException("Use 1–400 characters.");
        if (scope.Component != null) scope = scope with { Component = catalog.Resolve(scope.Component).Id };
        var allowed = catalog.Docs.SelectMany(d => d.Sections).Where(scope.Allows).ToDictionary(s => s.Key);
        var terms = Terms(query);
        var sections = allowed.Values.Select(s => (s.Key, Body: Terms(s.Input), Title: Terms(s.Meta.Title))).ToArray();
        var weights = terms.ToDictionary(t => t, t => 1 + Math.Log((sections.Length + 1d) /
            (1 + sections.Count(x => x.Body.Contains(t)))));
        var scores = sections.ToDictionary(s => s.Key, s => terms.Where(s.Body.Contains)
            .Order(StringComparer.Ordinal).Sum(t => weights[t] * (s.Title.Contains(t) ? 1.6 : 1)));
        var words = Positions(scores.Where(p => p.Value > 0).OrderByDescending(p => p.Value));

        // This corpus fits in memory. Compare the same eligible passages in both channels.
        var dense = vectors == null || allowed.Count == 0 ? new Dictionary<string, double>()
            : await vectors.SearchAsync(query, scope, allowed.Count, ct);
        if (dense.Keys.Any(key => !allowed.ContainsKey(key)))
            throw new InvalidDataException("Index differs from source. Run ingestion.");
        var semantic = Positions(dense.OrderByDescending(p => p.Value));
        var codes = terms.Where(t => t[0] < 128).ToHashSet();
        var exact = sections.Where(s => codes.Overlaps(s.Body)).Select(s => s.Key).ToHashSet();
        var coverage = sections.ToDictionary(s => s.Key,
            s => (double)terms.Count(s.Body.Contains) / Math.Max(1, terms.Count));
        var candidates = words.Keys.Union(semantic.Keys).Select(key =>
        {
            int? text = words.TryGetValue(key, out var a) ? a : null;
            int? vector = semantic.TryGetValue(key, out var b) ? b : null;
            double rrf = Vote(text) + Vote(vector);
            return new Hit(allowed[key], text, vector, exact.Contains(key), rrf, rrf, 0,
                vector == null ? null : dense[key], coverage[key]);
        }).ToArray();
        double? best = dense.Count == 0 ? null : dense.Values.Max();
        // An exact term or title lookup should not drift to an incidental example on a tied score.
        bool literalLookup = candidates.Any(h => h.TextRank == 1 &&
            h.Source.Input.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase));
        return policies.Select(p => Rank(candidates, scope, Math.Clamp(topK, 1, 20), best,
            literalLookup ? p with { SemanticTie = false } : p)).ToArray();
    }

    static Hit Adjust(Hit hit, Scope scope)
    {
        // A bounded preference, never a substitute for the scope filter or lexical evidence.
        if (scope.Project != null || scope.IncludeHistory || hit.TextRank == null) return hit;
        double bonus = hit.Source.Meta.State switch
        {
            "Current" => Math.Min(.40, .60 * hit.BaseScore),
            "Released" => .03 * hit.BaseScore,
            _ => 0
        };
        return hit with { AuthorityAdjustment = bonus, RankScore = hit.BaseScore + bonus };
    }

    Result Rank(Hit[] candidates, Scope scope, int limit, double? best, RankingPolicy policy)
    {
        var ordered = candidates.Select(h => policy.Authority ? Adjust(h, scope) : h)
            .OrderByDescending(h => h.IdentifierMatch).ThenByDescending(h => h.RankScore)
            .ThenBy(h => policy.SemanticTie ? h.VectorRank ?? int.MaxValue : h.TextRank ?? int.MaxValue)
            .ThenBy(h => h.TextRank ?? int.MaxValue).ThenBy(h => h.Source.Key, StringComparer.Ordinal).ToArray();
        var distinct = ordered.DistinctBy(h => h.Source.Meta.Id);
        var front = distinct.Take(Math.Min(3, limit)).ToArray();
        var hits = policy.Backfill
            ? front.Concat(ordered.ExceptBy(front.Select(h => h.Source.Key), h => h.Source.Key)).Take(limit).ToArray()
            : distinct.Take(limit).ToArray();

        // Describe observable evidence. Applicability is checked independently of relevance.
        var (band, caution, note) = hits switch
        {
            [] => ("NoMatch", true, "查無來源，請核對範圍或補充資料。"),
            _ when !hits.Any(h => h.Source.Meta.State == "Current")
                => ("ReferenceOnly", true, "僅有參考資料，現行規則未確認。"),
            _ when hits[0].Source.Meta.State != "Current"
                => ("CheckScope", true, "首筆並非現行規格，請核對適用範圍。"),
            [{ TextRank: null }, ..] => ("SemanticOnly", true, "只有語意相似，請補充線索並核對原文。"),
            [{ VectorRank: null }, ..] => ("TextOnly", false, "有詞彙命中，請讀取原文與例外。"),
            [{ TextRank: 1, VectorRank: 1 }, ..] => ("Agreement", false, "兩路首選相同，仍需核對情境。"),
            _ => ("Compare", true, "首段未同時排在兩路第一，請比對來源。")
        };
        // Scores are model-specific observations, never probabilities. Do not use another hit's cosine.
        var head = hits.FirstOrDefault();
        var evidence = head?.VectorScore;
        var strength = evidence switch { null => "Unavailable", < .60 => "Weak", < .70 => "Moderate", _ => "Strong" };
        if (policy.Guard)
        {
            if (strength == "Weak")
            {
                caution = true;
                note += " 首段向量相似度偏低，請確認原文是否直接回答。";
            }
            else if (strength == "Moderate" && head!.TermCoverage < .5)
            {
                caution = true;
                note += " 首段只涵蓋少部分查詢詞，請逐項核對。";
            }
            else if (band == "TextOnly")
            {
                caution = head!.TermCoverage < .5;
                note += " 缺少向量佐證。";
            }
        }
        return new(vectors == null ? "local" : "tei-qdrant", scope, band, caution, best, note, hits, strength, evidence);
    }
}
