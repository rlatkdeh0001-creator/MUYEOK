using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Muyeok.Core;

// --under-lock declares the caller's bench_lock.py run; it does not acquire a second lock.
if (args is not ["--under-lock", var input, var output])
    throw new ArgumentException("Measure --under-lock <balance.json> <new-directory>");
if (Path.Exists(output)) throw new IOException($"Already exists: {output}");

int[] seeds = [2026, 2529, 7, 42, 12345];
int[] stops = [720, 3600, 10800];
var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
using var data = File.OpenRead(input);
using var dll = File.OpenRead(typeof(Simulation).Assembly.Location);
var rules = Balance.Load(input);
var war = rules.WarCycle ?? throw new InvalidDataException("Missing war_cycle");
var points = rules.Map!.Cities;
if (rules.Cities.Count != 28 || !points.Keys.ToHashSet().SetEquals(rules.Cities.Keys) ||
    points.Any(a => points.Any(b => a.Key != b.Key && double.Hypot(a.Value[0] - b.Value[0], a.Value[1] - b.Value[1]) < 150)) ||
    rules.Time.GameDaysPerMonth != 30 || rules.RivalDifficulty != "normal" || rules.Rivals.Length == 0 ||
    rules.Finance is not { BankruptcyNegativeDays: > 0, ResetPositiveDays: > 0 } ||
    rules.Travel.Progression is not { OpenPassages: > 0 } ||
    war.RumorFillRatio != 0.7 || !double.IsFinite(war.GaugeThresholdDays) || war.GaugeThresholdDays <= 0)
    throw new InvalidDataException("Expected W2 live map, calendar, rivals and gauge rules");

Directory.CreateDirectory(output);
var raw = Path.Combine(output, "daily.jsonl.gz");
using (var file = new FileStream(raw, FileMode.CreateNew, FileAccess.Write, FileShare.None))
using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
using (var writer = new StreamWriter(gzip) { NewLine = "\n" })
    foreach (var seed in seeds) Observe(seed, writer);

static string Hash(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));
using var trace = File.OpenRead(raw);
using var manifest = new FileStream(Path.Combine(output, "manifest.json"), FileMode.CreateNew, FileAccess.Write);
JsonSerializer.Serialize(manifest, new {
    balanceSha256 = Hash(data), dllSha256 = Hash(dll), rawSha256 = Hash(trace), seeds, stops,
    cityCount = rules.Cities.Count, rules.RivalDifficulty, war.Auto, war.GaugeThresholdDays, war.RumorFillRatio,
    war.TensionDays, war.WarDays, war.PostwarDays, war.NpcGaugeShare, war.EmpireOffenseDebuff
}, json);

void Observe(int seed, TextWriter writer)
{
    var world = new Simulation(rules, "kornfeld", (ulong)seed);
    world.DebugSetCash(1_000_000m); // Fund only the stationary observer, after rival construction.
    var market = world.Market;
    var progress = market.Roads.Progress ?? throw new InvalidDataException("Missing road progression");
    bool Border(string a, string b) => rules.Cities[a].Realm != rules.Cities[b].Realm;
    var openings = new List<RoadUpgrade>();
    market.Roads.Upgraded += road => {
        // Step has already cleared Passages. Retain the event with the actual crossing day.
        if (road.Tier == RoadTier.Dirt && Border(road.A, road.B)) openings.Add(road);
    };
    var realms = market.RealmIds.ToArray();
    var cities = rules.Cities.ToLookup(c => c.Value.Realm, c => c.Key);
    var group = rules.FoodRule.Classes.Single();
    var expected = realms.ToDictionary(r => r, _ => 0m);
    var npc = new Dictionary<string, NpcFlow>();
    market.NpcFoodDelivered += (realm, raw, credited) =>
    {
        if (raw.Coefficient.Sign <= 0 || !npc.TryAdd(realm, new(raw, credited)))
            throw new InvalidDataException($"{seed} {realm} unexpected NPC flow");
        expected[realm] += credited;
    };
    var sales = new List<object>();
    void Watch(Simulation sim, string company) => sim.FoodDelivered += (city, units, credited) =>
    {
        if (units == 0) return;
        if (units < 0 || sim.Day != world.Day || market.Day != world.Day)
            throw new InvalidDataException($"{seed} D{world.Day} {company} delivery");
        var realm = rules.Cities[city].Realm;
        // A positive partial credit also sets the flag; only the remaining room is filled.
        const decimal maxRealmFood = long.MaxValue - int.MaxValue;
        if (credited) expected[realm] += Math.Min(maxRealmFood - expected[realm], units);
        sales.Add(new { seq = sales.Count + 1, company, city, units, credited,
                        food = market.RealmFood(realm), rumor = market.RallyRumor(realm) });
    };
    Watch(world, "observer");
    var interest = new HashSet<string>();
    foreach (var rival in world.Rivals)
    {
        Watch(rival.Sim, rival.Id);
        // ApplyFinance runs before the rival trades. Keep the existing ledger listener.
        rival.Sim.CashBook += (kind, _, _, _, _) => { if (kind == "interest") interest.Add(rival.Id); };
    }

    for (var day = 0; day <= stops[^1]; day++)
    {
        sales.Clear();
        npc.Clear();
        interest.Clear();
        openings.Clear();
        if (day > 0) world.AdvanceDay();
        if (world.Day != day || market.Day != day || world.Bankrupt || world.CityId != "kornfeld" || world.Destination != null)
            throw new InvalidDataException($"{seed} expected D{day}, actual {world.Day}/{market.Day} at {world.CityId}");
        var wars = market.ExportWars() ?? [];
        foreach (var w in wars)
            if (w.Phase == WarPhase.Postwar && w.DaysLeft == war.PostwarDays) expected[w.A] = expected[w.B] = 0;
        var states = realms.ToDictionary(r => r, r => {
            var food = market.RealmFood(r);
            if (food != expected[r]) throw new InvalidDataException($"{seed} D{day} {r} {food} != {expected[r]}");
            // Diagnostics only: the independent replay uses today's integer populations.
            return new { food, need = cities[r].Sum(c => market.DailyNeed(c, group)),
                         threshold = market.RealmThreshold(r), rumor = market.RallyRumor(r) };
        });
        var snapshot = day != 0 && !stops.Contains(day) ? null : new {
            city = world.CityId, world.Cash,
            rivals = world.Rivals.ToDictionary(r => r.Id, r => new {
                city = r.Sim.CityId, r.Sim.Day, r.Sim.Cash, r.Bankrupt, r.Worth, r.Sim.Wagons,
                herd = r.Sim.Horses.GroupBy(h => h).ToDictionary(g => g.Key, g => g.Count()),
                cargo = rules.Goods.Keys.Sum(g => r.Sim.AverageCost(g) * r.Sim.Quantity(g))
            })
        };
        writer.WriteLine(JsonSerializer.Serialize(new {
            seed, world.Day, marketDay = market.Day, states, sales, snapshot,
            npc = realms.ToDictionary(r => r, r => npc.GetValueOrDefault(r, NpcFlow.Empty)),
            people = rules.Cities.Keys.ToDictionary(c => c, market.Population),
            finance = world.Rivals.ToDictionary(r => r.Id, r => new {
                interest = interest.Contains(r.Id), r.Sim.NegativeDays, positiveStreak = r.Sim.MeasurePositiveStreak, r.Bankrupt
            }),
            openings,
            passages = world.WorldRoutes.Where(r => r.Offroad && Border(r.A, r.B))
                .Select(r => new RoadTraffic(r.A, r.B, progress.Passages(r.A, r.B))),
            borders = realms.SelectMany(a => market.NeighborRealms(a).Where(b => string.CompareOrdinal(a, b) < 0)
                .Select(b => new[] { a, b })),
            wars = wars.Select(w => new { w.A, w.B, phase = w.Phase.ToString(), left = w.DaysLeft,
                opening = w.Opening ?? throw new InvalidDataException("Missing W2 opening") })
        }, json));
        if (snapshot != null) Console.WriteLine($"seed={seed} world={world.Day} market={market.Day}");
    }
}

// Emit the exact sum as a JSON number, not a rounded decimal projection. The
// extra marker is forbidden on ordinary rows, including inactive days.
readonly record struct NpcFlow
{
    public JsonElement Raw { get; }
    public decimal Credited { get; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Wide { get; }
    internal static readonly NpcFlow Empty = new(default, 0);

    internal NpcFlow(NpcTotal total, decimal credited)
    {
        var text = total.ToString();
        Raw = JsonElement.Parse(text);
        Credited = credited;
        Wide = !Raw.TryGetDecimal(out var n) || !WarFoodRatio.MatchesDecimal(text, n);
    }
}

namespace Muyeok.Core
{
    public sealed partial class Simulation
    {
        internal int MeasurePositiveStreak => _positiveStreak;
    }
}
