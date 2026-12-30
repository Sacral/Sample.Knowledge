using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Sample.Knowledge.Core;

namespace Sample.Knowledge.Tools;

// Local, single-process JSONL. Never write arbitrary prompts or exception messages.
public sealed class SearchLog(Catalog catalog, ILogger<SearchLog> logger)
{
    static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };
    readonly string? directory = Environment.GetEnvironmentVariable("SHOP_QUERY_LOG_DIR");
    readonly string policy = Environment.GetEnvironmentVariable("SHOP_QUERY_LOG") ?? "summary";
    readonly SemaphoreSlim writer = new(1, 1);
    int warned;

    static string? Safe(string? input, IEnumerable<string> known) =>
        input == null || known.Contains(input, StringComparer.OrdinalIgnoreCase) ? input : "[redacted]";

    public async Task RecordAsync(string query, int topK, Scope scope, Result? result, long elapsedMs, Exception? failure)
    {
        if (string.IsNullOrWhiteSpace(directory) || policy is not ("summary" or "titles")) return;
        try
        {
            var headers = catalog.Docs.Select(d => d.Meta);
            var record = new
            {
                timeUtc = DateTime.UtcNow,
                tool = "find_sources",
                policy,
                query = policy == "titles" && headers.Any(h => h.Title == query) ? query : null,
                topK,
                project = Safe(scope.Project, headers.Select(h => h.Project)),
                component = Safe(scope.Component, catalog.Components.SelectMany(c => c.Aliases.Append(c.Id).Append(c.Title))),
                platform = Safe(scope.Platform, headers.Select(h => h.Platform)),
                scope.IncludeHistory,
                outcome = failure != null ? "error" : result?.Hits.Length == 0 ? "empty" : "ok",
                elapsedMs,
                mode = result?.Mode ?? (VectorStore.Enabled ? "tei-qdrant" : "local"),
                count = result?.Hits.Length,
                uniqueDocuments = result?.UniqueDocuments,
                topScore = result?.TopScore,
                evidenceScore = result?.EvidenceScore,
                scoreBand = result?.ScoreBand,
                band = result?.Band,
                lowConfidence = result?.LowConfidence,
                documents = result?.Hits.Select(h => new
                {
                    h.Source.Meta.Id, h.Source.Meta.Title, h.Source.Meta.State, h.Source.Key, h.TextRank, h.VectorRank,
                    h.BaseScore, h.AuthorityAdjustment, h.VectorScore, h.TermCoverage
                }).ToArray() ?? [],
                errorCode = failure switch
                {
                    null => null,
                    OperationCanceledException => "canceled",
                    ArgumentException => "invalid_input",
                    HttpRequestException => "service_error",
                    _ => "search_failed"
                }
            };
            var line = JsonSerializer.Serialize(record, Format);
            await writer.WaitAsync();
            try
            {
                Directory.CreateDirectory(directory);
                await File.AppendAllTextAsync(Path.Combine(directory, "queries.jsonl"), line + "\n");
            }
            finally { writer.Release(); }
        }
        catch (Exception)
        {
            if (Interlocked.Exchange(ref warned, 1) == 0)
                logger.LogWarning("Could not append query log. Check mount permissions and disk space.");
        }
    }
}
