using Sample.Knowledge.Core;
using System.Text.Json;

if (args is ["--draft", var path])
{
    Console.WriteLine(TextExtractor.Draft(path));
    return;
}
var catalog = new Catalog(Catalog.FindRoot());
Console.WriteLine($"{catalog.Docs.Length} documents, {catalog.Docs.Sum(d => d.Sections.Length)} sections, revision {catalog.Revision[..12]}");
if (!VectorStore.Enabled)
{
    Console.WriteLine("Local validation only. Set SHOP_MODE=vector for TEI + Qdrant.");
    return;
}
var state = IngestionRunner.StatePath;
using var store = new VectorStore(catalog, state);
var stats = await new IngestionRunner(state, store, FigureLibrary.Location(state)).RunAsync(catalog, args.Contains("--allow-removal"), args.Contains("--rebuild"));
Console.WriteLine(JsonSerializer.Serialize(stats, Catalog.Json));
