using System.Globalization;
using Muyeok.Core;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var root = args[0];
var what = args.Length > 1 ? args[1] : "grid";
var live = Balance.Load(Path.Combine(root, "balance-data", "p0_economy.json"));
bool IsFood(string g) => live.FoodRule.Classes.Contains(live.Goods[g].Class);

Simulation Party(bool calm, string origin, ulong seed)
{
    var data = live;
    var horses = (int)((20 - data.Encounters.Power.PerPerson) / data.Encounters.Power.PerHorse);
    var rules = data with
    {
        Player = data.Player with { StartParty = new StartParty(Enumerable.Repeat("normal", horses).ToArray(), 0), StartingCash = 10000m, CargoCapacity = null },
        Rivals = [], RivalMeet = null,
        Encounters = calm ? data.Encounters with { ChancePerDay = data.Encounters.ChancePerDay.ToDictionary(p => p.Key, _ => 0.0) } : data.Encounters,
        PriceModel = calm ? data.PriceModel with { Events = null } : data.PriceModel,
    };
    return new Simulation(rules, origin, seed);
}
AutoStop S(string c) => new(c, new(), new());
void SetFlags(string v)
{
    ProbeFlags.NoFloor = v.Contains("F"); ProbeFlags.SubtractHeld = v.Contains("H"); ProbeFlags.PerUnit = v.Contains("U");
    ProbeFlags.CapSell = v.Contains("C"); ProbeFlags.OracleSell = v.Contains("O");
    ProbeFlags.KeepFood = v.Contains("K"); ProbeFlags.DepthFloor = v.Contains("D"); ProbeFlags.NextOnly = v.Contains("N");
}

var routes = new Dictionary<string, string[]>
{
    ["K-T-S"] = ["kornfeld", "tiel", "salzbrueck"],
    ["K-T"] = ["kornfeld", "tiel"],
    ["K-S"] = ["kornfeld", "salzbrueck"],
    ["T-S"] = ["tiel", "salzbrueck"],
    ["T-E"] = ["tiel", "eisenburg"],
    ["E-T-K"] = ["eisenburg", "tiel", "kornfeld"],
    ["T-Ta"] = ["tiel", "tamast"],
};

if (what == "trace")
{
    var mode = args[2]; SetFlags(args.Length > 3 ? args[3] : "");
    var stops = routes[args.Length > 4 ? args[4] : "K-T-S"];
    var sim = Party(true, stops[0], 2529);
    var until = args.Length > 5 ? int.Parse(args[5]) : 20;
    sim.CashBook = (k, c, s, u, a) =>
    {
        if (sim.Day > until || k is "debug" or "upkeep" or "interest") return;
        if (k != "buy" && k != "sell") { Console.WriteLine($"d{sim.Day,3} {c,-10} {k} {s} {u} {a:F1}"); return; }
        var line = $"d{sim.Day,3} {c,-10} {k,-4} {s,-12} {u,3} @{Math.Abs(a) / Math.Max(1, u),7:F2}";
        if (k == "buy" && !IsFood(s))
            line += "  | expect/actual sell: " + string.Join(", ", stops.Where(x => x != c && sim.Market.CanSell(x, s))
                .Select(x => $"{x}={sim.ExpectedSell(x, s):F1}/{sim.Market.SellPrice(x, s):F1}"));
        if (k == "sell") line += $"  | left {sim.Quantity(s)}";
        Console.WriteLine(line);
    };
    if (!sim.ConfigureAutoTrade(mode, stops.Select(S).ToList()) || !sim.StartAutoTrade()) throw new Exception("start");
    var lastCity = "";
    for (var d = 0; d < until * 4; d++)
    {
        sim.CatchUp(0.25);
        if (sim.CityId != lastCity) { lastCity = sim.CityId; Console.WriteLine($"== d{sim.Day} at {sim.CityId} cash {sim.Cash:F0} cargo {sim.CargoCount}: " + string.Join(", ", sim.CargoSummary().Select(p => $"{p.Key} {p.Value.Units}"))); }
    }
    Console.WriteLine($"day {sim.Day} cash {sim.Cash:F0} cargo {sim.CargoCount} laps {sim.AutoLaps} :: " +
        string.Join(", ", sim.CargoSummary().Select(p => $"{p.Key} {p.Value.Units} (cost {p.Value.Cost / p.Value.Units:F1})")));
    return;
}

// grid: route x variant -> cash at 30/90, laps, cargo held at the end
var variants = what == "grid" ? new[] { "auto", "P", "P+F", "P+H", "P+U", "P+C", "P+O", "P+FH", "P+FC", "P+FHC", "P+FHUC" } : args.Skip(2).ToArray();
var totals = new Dictionary<string, (decimal Calm, decimal Rough)>();
var seeds = new (bool Calm, ulong Seed)[] { (true, 2529), (false, 2529), (false, 7), (false, 99) };
Console.WriteLine("route  variant   calm30  calm90 | rough90(avg of 3 seeds) | laps cargo heldCost | sales goodsBuy food");
foreach (var (name, stops) in routes)
    foreach (var v in variants)
    {
        var mode = v.StartsWith("auto") ? "auto" : "profit";
        SetFlags(v.StartsWith("auto") ? v[4..] : v);
        decimal c30 = 0, c90 = 0, sales = 0, buys = 0, food = 0, heldCost = 0; int laps = 0, cargo = 0; var rough = new List<decimal>();
        foreach (var (calm, seed) in seeds)
        {
            var sim = Party(calm, stops[0], seed);
            decimal s1 = 0, b1 = 0, f1 = 0;
            sim.CashBook = (k, c, s, u, a) => { if (k == "sell") s1 += a; else if (k == "buy") { if (IsFood(s)) f1 -= a; else b1 -= a; } };
            if (!sim.ConfigureAutoTrade(mode, stops.Select(S).ToList()) || !sim.StartAutoTrade()) throw new Exception("start " + name);
            sim.CatchUp(30 - sim.Day);
            var cash30 = sim.Cash;
            sim.CatchUp(90 - sim.Day);
            if (calm) { c30 = cash30; c90 = sim.Cash; laps = sim.AutoLaps; cargo = sim.CargoCount; heldCost = sim.CargoSummary().Values.Sum(l => l.Cost); sales = s1; buys = b1; food = f1; }
            else rough.Add(sim.Cash);
        }
        var t = totals.GetValueOrDefault(v); totals[v] = (t.Calm + c90 - 10000, t.Rough + rough.Average() - 10000);
        Console.WriteLine($"{name,-6} {v,-8} {c30,7:F0} {c90,7:F0} | {rough.Average(),7:F0} ({string.Join("/", rough.Select(r => r.ToString("F0")))}) | {laps,3} {cargo,4} {heldCost,7:F0} | {sales,7:F0} {buys,7:F0} {food,5:F0}");
    }

Console.WriteLine("TOTAL gain over 7 routes (90d, start 10000 each):");
foreach (var (v, t) in totals) Console.WriteLine($"  {v,-9} calm {t.Calm,8:F0}   rough(avg3) {t.Rough,8:F0}");
