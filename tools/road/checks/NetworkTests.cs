using System.Text.Json;
using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    static Balance Quiet(Balance live) => live with {
        Rivals = [], Encounters = live.Encounters with { ChancePerDay = new() },
        PriceModel = live.PriceModel with { Events = null, Noise = null }
    };

    static Balance Timed(Balance live) => Quiet(live) with {
        Supply = live.Supply with { PerHorseMonth = 0, PerPersonMonth = 0 }
    };

    static Route Edge(Simulation sim, string a, string b) => sim.WorldRoutes.Single(r =>
        r.A == a && r.B == b || r.A == b && r.B == a);

    static void Refuse(Simulation sim, string a, string b, int step)
    {
        var revision = sim.RoadRevision;
        var before = sim.Save();
        Check(!sim.DebugRoadTier(a, b, step) && sim.RoadRevision == revision && sim.Save() == before,
            $"invalid edit changed state: {a}/{b} step {step}");
    }

    static void Step(Simulation sim, string a, string b, int step)
    {
        var before = Edge(sim, a, b);
        var next = Tiers[Array.IndexOf(Tiers, before.Tier) + step];
        var revision = sim.RoadRevision;
        Check(sim.DebugRoadTier(a, b, step) && sim.RoadRevision > revision, $"edit {a}/{b} -> {next}");
        Check(Edge(sim, b, a) == (before with { Tier = next }), $"wrong tier or geometry: {a}/{b} -> {next}");
    }

    public static void Network(Balance live)
    {
        var rules = Quiet(live);
        var baseline = rules.TravelRoutes.ToArray();
        foreach (var city in rules.Cities.Keys)
        {
            var sim = new Simulation(rules, city, 44);
            var adjacent = baseline.Where(r => r.A == city || r.B == city)
                .Select(r => r.A == city ? r : r.Reverse()).ToDictionary(r => r.B);
            var direct = sim.DirectRoutes().ToDictionary(r => r.B);
            Check(direct.Count == adjacent.Count && adjacent.All(p => direct[p.Key] == p.Value), $"direct neighbors of {city}");
            foreach (var other in rules.Cities.Keys.Where(c => !adjacent.ContainsKey(c)))
                Check(!sim.BeginDirectTravel(other) && !sim.DebugRoadTier(city, other, 1), $"invented border {city}/{other}");
            Check(sim.WorldRoutes.Count == 67 && sim.WorldRoutes.ToHashSet().SetEquals(baseline), $"changed map at {city}");
        }
        // Direct travel includes unbuilt borders. Starting market neighbors do not.
        // Force a price line for every listing so that absence cannot be a quiet market.
        var border = new Simulation(rules with { Rumors = rules.Rumors with { Threshold = -1, CapitalWorldChance = 0 } }, "beaumarche");
        var quotes = border.RumorPool().Where(r => r.Kind is "shortage" or "glut").Select(r => r.Place).ToHashSet();
        Check(quotes.SetEquals(["weidenfeld", "lamarche"]) && !border.Market.NeighborRealms("aquitania").Contains("morkia") &&
            border.BeginDirectTravel("tamast"), "travel adjacency confused with market neighbors");
        var world = new Simulation(rules, "tiel", 44);
        var initial = world.Save();
        var map = JsonSerializer.Serialize(rules.Map);
        var links = rules.Travel.Links!.ToArray();
        foreach (var step in new[] { -2, 0, 2, int.MinValue, int.MaxValue }) Refuse(world, "westheim", "tiel", step);
        Refuse(world, "tiel", "tiel", 1);
        Refuse(world, "tiel", "unknown", -1);
        Refuse(world, "tiel", "kornfeld", 1);
        Refuse(world, "salzbrueck", "sandburg", -1);
        // Walk every surveyed and unsurveyed link down to none and back, alternating endpoint order.
        foreach (var road in baseline)
        {
            var tier = Array.IndexOf(Tiers, road.Tier);
            for (int i = tier; i > 0; --i) Step(world, road.B, road.A, -1);
            for (int i = 0; i < Math.Max(1, tier); ++i) Step(world, road.A, road.B, 1);
            if (tier == 0) Step(world, road.B, road.A, -1);
            Check(Edge(world, road.A, road.B) == road, $"round trip {road.A}/{road.B}");
        }
        Check(world.Save() == initial && rules.TravelRoutes.SequenceEqual(baseline) && links.SequenceEqual(rules.Travel.Links!) &&
            JsonSerializer.Serialize(rules.Map) == map, "edits leaked into input, geometry, or unrelated state");
        Console.WriteLine("PASS R1 adjacency: only shared borders, both edit directions, revision, bounds and fixed survey/map");
    }

    public static void ValidateInput(Balance rules, string path)
    {
        var input = JsonNode.Parse(File.ReadAllText(path))!["travel"]!;
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        Balance Change(Action<JsonNode> edit)
        {
            var travel = input.DeepClone();
            edit(travel);
            return rules with { Travel = travel.Deserialize<TravelRules>(options)! };
        }
        void Invalid(Action<JsonNode> edit, string reason) => Reject(() => { _ = Change(edit).TravelRoutes; }, reason);
        foreach (var key in Tiers.Skip(2))
        {
            Invalid(t => t[key]!["speed_mult"] = 0, $"zero {key} speed");
            Invalid(t => t[key]!["speed_mult"] = -1, $"negative {key} speed");
            Invalid(t => t.AsObject().Remove(key), $"partial R1 table without {key}");
        }
        Invalid(t => t["links"]![0]!["tier"] = "asphalt", "unknown initial tier");
        Invalid(t => t["links"]!.AsArray().RemoveAt(0), "missing surveyed link");
        Invalid(t => t["links"]!.AsArray().Add(new JsonObject { ["a"] = "westheim", ["b"] = "tiel", ["tier"] = "gravel" }), "reverse duplicate");
        // Distinct non-default values prove the three new rates are read from data, not literals.
        var tuned = Change(t => {
            t["gravel"]!["speed_mult"] = 1.125;
            t["paved"]!["speed_mult"] = 1.375;
            t["imperial"]!["speed_mult"] = 1.875;
        });
        var world = new Simulation(Quiet(tuned), "tiel");
        foreach (var mult in new[] { 1.125, 1.375, 1.875 })
        {
            if (mult != 1.125) Step(world, "westheim", "tiel", 1);
            var road = world.DirectRoutes().Single(r => r.B == "westheim");
            Near(world.EstimateDays(road), 217 / (Base * mult), "data-driven estimate");
        }
        Console.WriteLine("PASS R1 validation: invalid rates, incomplete table, malformed links and balance-driven times");
    }
}
