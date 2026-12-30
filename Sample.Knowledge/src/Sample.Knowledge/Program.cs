using Sample.Knowledge.Core;
using Sample.Knowledge;
using Sample.Knowledge.Tools;

var builder = WebApplication.CreateBuilder(args);
var container = Environment.GetEnvironmentVariable("SHOP_CONTAINER") == "true";
builder.WebHost.UseUrls(container ? "http://0.0.0.0:6254" : "http://127.0.0.1:6254");
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Warning);
var catalog = new Catalog(Catalog.FindRoot());
using var store = VectorStore.Enabled ? new VectorStore(catalog, IngestionRunner.StatePath) : null;
var search = new DocumentSearchService(catalog, store);
builder.Services.AddSingleton(catalog);
builder.Services.AddSingleton(search);
builder.Services.AddSingleton<SearchLog>();
builder.Services.AddSingleton(store == null ? new ImageReader(catalog) :
    new ImageReader(catalog, IngestionRunner.StatePath, FigureLibrary.Location(IngestionRunner.StatePath), store.ModelKey));
builder.Services.AddMcpServer().WithHttpTransport(o => o.Stateless = true).WithTools<AiSkillTools>();
var app = builder.Build();
app.Use(async (ctx, next) =>
{
    var origin = ctx.Request.Headers.Origin.ToString();
    if (ctx.Request.Host.Host is not ("localhost" or "127.0.0.1") ||
        (origin.Length != 0 && origin != $"http://{ctx.Request.Host}"))
    {
        ctx.Response.StatusCode = 403;
        return;
    }
    ctx.Response.Headers.ContentSecurityPolicy = "default-src 'self'; object-src 'none'; frame-ancestors 'none'";
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapMcp("/mcp");
app.MapGet("/api/overview", () => new
{
    revision = catalog.Revision[..12],
    mode = store == null ? "Local" : "TEI + Qdrant",
    documents = catalog.Docs.Length,
    components = catalog.Components,
    orders = PrintShop.Jobs
});
app.MapGet("/api/impact/{component}", (string component) =>
    catalog.Components.Any(c => c.Id == component) ? Results.Ok(catalog.Impact(component)) : Results.NotFound());
app.MapGet("/api/trace/{id}", (string id) =>
    PrintShop.Jobs.Any(j => j.Id == id) ? Results.Ok(new
    {
        now = PrintShop.Trace(id),
        preview = PrintShop.PreviewApproval(id)
    }) : Results.NotFound());
app.MapGet("/api/search", async (string q, bool? history, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(q) || q.Length > 400) return Results.BadRequest();
    var result = await search.SearchAsync(q, new Scope(IncludeHistory: history == true), 5, ct);
    return Results.Ok(result);
});
app.Run();
