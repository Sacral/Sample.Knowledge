namespace Sample.Knowledge.Core;

public record Paper(string Sku, string Name, string Ink, int Sheets);
public record Job(string Id, string Run, string Paper, int Tiles, int Revision, int? Approved,
    bool Paid, bool Foil, string Parcel)
{
    public bool Signed => Approved == Revision;
    public bool Eligible => Signed && Paid;
}
public record RunPlan(string Run, int ReadyTiles, int HeldTiles, int Sheets, int BlankTiles,
    string Decision, string[] Admitted, string[] Waiting);
public record ParcelItem(string Id, int Tiles);
public record ParcelPlan(string Parcel, string[] Runs, string[] Sleeves, int Mailers, string Decision,
    int ParcelTiles, int TilesPerMailer, ParcelItem[] Items);

// A snapshot supplied by a fictional storefront. All calculations are side-effect free.
public static class PrintShop
{
    public static readonly Paper[] Papers = [
        new("MIST", "霧面棉卡", "藍黑", 6), new("REEF", "珊瑚紋卡", "磚紅", 4),
        new("DUNE", "沙丘再生卡", "松綠", 0)
    ];
    public static readonly Job[] Jobs = [
        new("INK-41","WAVE-A","MIST",5,1,1,true,false,"BAG-1"),
        new("INK-42","WAVE-A","MIST",3,3,2,true,true,"BAG-2"),
        new("INK-43","WAVE-A","MIST",3,1,1,true,false,"BAG-3"),
        new("INK-44","WAVE-B","REEF",8,2,2,true,true,"BAG-1"),
        new("INK-45","WAVE-B","REEF",4,1,1,true,false,"BAG-4"),
        new("INK-46","WAVE-B","REEF",2,1,1,false,false,"BAG-5"),
        new("INK-47","WAVE-C","DUNE",13,1,1,true,false,"BAG-6")
    ];
    public static Job Order(string id) => Jobs.Single(j => j.Id == id);
    public static string[] Holds(Job job) =>
        [.. !job.Paid ? new[]{"PAYMENT"} : Array.Empty<string>(),
         .. !job.Signed ? new[]{"PROOF_REVISION"} : Array.Empty<string>()];

    public static RunPlan PlanSheet(string run, Job[]? snapshot = null)
    {
        var rows = (snapshot ?? Jobs).Where(j => j.Run == run).ToArray();
        var paper = Papers.Single(p => p.Sku == rows.Select(j => j.Paper).Distinct().Single());
        int tiles = rows.Where(j => j.Eligible).Sum(j => j.Tiles);
        int sheets = (tiles + 11) / 12;
        string decision = tiles < 9 ? "POOLING" : sheets > paper.Sheets ? "NO_PAPER" : "READY";
        return new(run, tiles, rows.Sum(j => j.Tiles) - tiles, sheets, sheets * 12 - tiles, decision,
            rows.Where(j => j.Eligible).Select(j => j.Id).ToArray(),
            rows.Where(j => !j.Eligible).Select(j => j.Id).ToArray());
    }

    public static RunPlan PreviewApproval(string id)
    {
        var job = Order(id);
        return PlanSheet(job.Run, Jobs.Select(j => j.Id == id ? j with { Approved = j.Revision } : j).ToArray());
    }

    public static int DryMinutes(Job job) => job.Foil ? 45 : 15;
    public static ParcelPlan PlanParcel(string parcel)
    {
        var rows = Jobs.Where(j => j.Parcel == parcel).ToArray();
        if (rows.Length == 0) throw new ArgumentException("Unknown parcel");
        var runs = rows.Select(j => j.Run).Distinct().ToArray();
        bool ready = rows.All(j => j.Eligible) && runs.All(r => PlanSheet(r).Decision == "READY");
        // Runs determine readiness. Only this parcel's line items consume its mailers.
        const int capacity = 20;
        var items = rows.Select(j => new ParcelItem(j.Id, j.Tiles)).ToArray();
        int tiles = items.Sum(i => i.Tiles);
        return new(parcel, runs, rows.Where(j => j.Foil).Select(j => j.Id).ToArray(),
            (tiles + capacity - 1) / capacity, ready ? "CAN_SCHEDULE" : "WAIT_ALL", tiles, capacity, items);
    }

    public static object Trace(string id)
    {
        var j = Order(id);
        var batch = PlanSheet(j.Run);
        return new
        {
            j.Id,
            j.Paid,
            j.Revision,
            j.Approved,
            holds = Holds(j),
            batch,
            parcel = PlanParcel(j.Parcel),
            evidence = new[] { "proof", "pool", "dispatch" }
        };
    }
}
