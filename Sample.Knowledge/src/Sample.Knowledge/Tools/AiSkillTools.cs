using System.ComponentModel;
using System.Diagnostics;
using Sample.Knowledge.Tools;
using System.Text.Json;
using ModelContextProtocol.Server;
using ModelContextProtocol.Protocol;
using Sample.Knowledge.Core;

namespace Sample.Knowledge;

[McpServerToolType]
public sealed class AiSkillTools(Catalog catalog, DocumentSearchService search, SearchLog log, ImageReader images, ILogger<AiSkillTools> logger)
{
    static string Json(object result) => JsonSerializer.Serialize(result, Catalog.Json);
    static readonly Dictionary<string, string> Skills = Directory.GetFiles(
        Path.Combine(AppContext.BaseDirectory, "ai", "skills"), "*.md")
        .ToDictionary(f => Path.GetFileNameWithoutExtension(f), File.ReadAllText);

    [McpServerTool(Name = "guidebook", ReadOnly = true), Description("省略 name 可列出 Skill 名稱。傳入名稱可讀取該流程的查詢與停止條件。")]
    public string Guide(string? name = null) => name == null ? Json(Skills.Keys.Order()) :
        Skills.GetValueOrDefault(name, "Unknown skill");

    [McpServerTool(Name = "find_sources", ReadOnly = true), Description("找出處，前三筆優先不同文件，再補相關段落。核對 state、範圍與原文，lowConfidence 時請逐項查證。分帶不是答案正確率，找不到直接證據要明說。圖解請用命中段落的 images[].imageId 呼叫 document_image。查歷史請開啟 includeHistory。")]
    public async Task<string> Search(string query, int topK = 5, string? project = null, string? component = null,
        string? platform = null, bool includeHistory = false, CancellationToken ct = default)
    {
        var scope = new Scope(project, component, platform, includeHistory);
        var timer = Stopwatch.StartNew();
        Sample.Knowledge.Core.Result result;
        try { result = await search.SearchAsync(query, scope, topK, ct); }
        catch (Exception error)
        {
            await log.RecordAsync(query, topK, scope, null, timer.ElapsedMilliseconds, error);
            throw;
        }
        await log.RecordAsync(query, topK, scope, result, timer.ElapsedMilliseconds, null);
        logger.LogInformation("Search {Mode} {Band} {Count} low={Low} top={Top}",
            result.Mode, result.Band, result.Hits.Length, result.LowConfidence, result.TopScore);
        return Json(result);
    }

    [McpServerTool(Name = "document_image", ReadOnly = true),
     Description("依 find_sources 命中段落的 images[].imageId 取回原始 PNG 與圖說。沿用原查詢範圍，僅提供現行文件。")]
    public CallToolResult DocumentImage(string imageId, string? project = null, string? component = null,
        string? platform = null)
    {
        try
        {
            var figure = images.Get(imageId, new Scope(project, component, platform));
            var source = figure.Source;
            var note = Json(new { source.Key, source.Meta.Id, source.Meta.Title, source.Heading,
                figure.Reference.Alt, figure.Reference.ImageId, figure.Reference.Sha256 });
            return new CallToolResult
            {
                Content = [
                    new TextContentBlock { Text = note },
                    // The MCP SDK expects UTF-8 bytes of the base64 field, not the raw PNG.
                    new ImageContentBlock
                    {
                        Data = System.Text.Encoding.UTF8.GetBytes(Convert.ToBase64String(figure.Bytes)),
                        MimeType = figure.Reference.MimeType
                    }
                ]
            };
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException
            or UnauthorizedAccessException or JsonException)
        {
            return new CallToolResult
            {
                IsError = true,
                Content = [new TextContentBlock { Text = "圖片無法取得。請確認範圍並重新搜尋最新段落。" }]
            };
        }
    }

    [McpServerTool(Name = "proof_diagram", ReadOnly = true), Description("按文件 ID 讀取目錄核准的 SVG 原文及相對路徑。")]
    public string Image(string documentId)
    {
        var header = catalog.Docs.Single(d => d.Meta.Id == documentId).Meta;
        var path = header.Image;
        return path == null ? "No image" : Json(new { path, svg = catalog.Figures.LegacySvg(header) });
    }

    [McpServerTool(Name = "component_map", ReadOnly = true), Description("省略 component 取得元件清單。傳入代號或別名查負責小隊、上游、直接下游與完整影響範圍（含起點）。")]
    public string Map(string? component = null)
    {
        if (component == null) return Json(catalog.Components.Select(c => new { c.Id, c.Title, c.Aliases }));
        var start = catalog.Resolve(component);
        var direct = catalog.Components.Where(c => c.DependsOn.Contains(start.Id)).Select(c => c.Id).Order();
        return Json(new { component = start, direct, affected = catalog.Impact(start.Id) });
    }

    [McpServerTool(Name = "data_usage", ReadOnly = true), Description("以實體或方法的確切名稱，核對直接讀寫、宣告方法及來源文件。")]
    public string Usage(string entity) => Json(catalog.Lineage(entity));

    [McpServerTool(Name = "paper_catalog", ReadOnly = true), Description("紙材、配色和可用整張數。")]
    public string Papers() => Json(PrintShop.Papers);

    [McpServerTool(Name = "list_orders", ReadOnly = true), Description("列出情境中的合成訂單和印次。")]
    public string Orders() => Json(PrintShop.Jobs);

    [McpServerTool(Name = "order_detail", ReadOnly = true), Description("以訂單編號讀取快照。")]
    public string Detail(string id) => Json(PrintShop.Order(id));

    [McpServerTool(Name = "proof_check", ReadOnly = true), Description("比較稿件與簽樣的版次。")]
    public string Proof(string id)
    {
        var j = PrintShop.Order(id);
        return Json(new { j.Revision, j.Approved, j.Signed });
    }

    [McpServerTool(Name = "order_holds", ReadOnly = true), Description("查個別訂單的阻擋原因。")]
    public string Holds(string id) => Json(PrintShop.Holds(PrintShop.Order(id)));

    [McpServerTool(Name = "sheet_plan", ReadOnly = true), Description("按印次計算格數、用紙、空格及決策。")]
    public string Plan(string run) => Json(PrintShop.PlanSheet(run));

    [McpServerTool(Name = "preview_approval", ReadOnly = true), Description("只試算確認最新校樣後的印次，不變更訂單。")]
    public string Preview(string id) => Json(PrintShop.PreviewApproval(id));

    [McpServerTool(Name = "drying_time", ReadOnly = true), Description("估算單筆訂單的乾燥分鐘數。")]
    public string Dry(string id) => Json(new { minutes = PrintShop.DryMinutes(PrintShop.Order(id)) });

    [McpServerTool(Name = "parcel_plan", ReadOnly = true), Description("按袋回傳 items、袋內總格數 parcelTiles、每封容量 tilesPerMailer 與外封數 mailers。只用袋內明細計算外封。runs 用來核對排程，整批可能含其他袋的訂單。")]
    public string Parcel(string parcel) => Json(PrintShop.PlanParcel(parcel));

    [McpServerTool(Name = "order_trace", ReadOnly = true), Description("串聯付款、校樣、印次、合寄及參考規格。")]
    public string Trace(string id) => Json(PrintShop.Trace(id));

    [McpServerTool(Name = "run_trace", ReadOnly = true), Description("由印次回查合格及待補件訂單，逐筆附原因。")]
    public string Run(string run) => Json(PrintShop.Jobs.Where(j => j.Run == run)
        .Select(j => new { j.Id, j.Tiles, holds = PrintShop.Holds(j) }));
}
