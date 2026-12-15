using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    public static void ProgressInput(Balance live)
    {
        var config = live.Travel.Progression!;
        void Bad(RoadProgressRules value, string key) => Reject(() => {
            _ = (live with { Travel = live.Travel with { Progression = value } }).TravelRoutes;
        }, "R2 " + key);
        Bad(config with { CheckDays = 0 }, "cycle");
        Bad(config with { RumorFraction = 0 }, "zero rumor threshold");
        Bad(config with { RumorFraction = double.NaN }, "non-finite rumor threshold");
        Bad(config with { RumorFraction = 1 }, "rumor at completion");
        Bad(config with { OpenPassages = 0 }, "passage count");
        Bad(config with { Gravel = -1 }, "gravel");
        Bad(config with { Paved = config.Gravel }, "non-increasing targets");
        Bad(config with { Imperial = double.NaN }, "non-finite target");
        Bad(config with { NpcPoints = -1 }, "NPC");
        Bad(config with { OrdinaryPoints = 0 }, "ordinary");
        Bad(config with { MaterialPoints = double.PositiveInfinity }, "material");
        Bad(config with { Materials = ["silica", "silica"] }, "duplicate material");
        Bad(config with { Materials = ["unknown"] }, "unknown material");
        var tuned = Timed(live) with { Travel = live.Travel with { Progression = config with {
            CheckDays = 5, OpenPassages = 2, NpcPoints = 0, Gravel = 6 } } };
        var sim = SeedGauges(new Simulation(tuned, "mittelfeld"), ("mittelfeld", 7));
        sim.AdvanceTime(4);
        Check(Edge(sim,"mittelfeld","tiel").Tier == "dirt", "early custom cycle");
        sim.AdvanceDay();
        Check(Edge(sim,"mittelfeld","tiel").Tier == "gravel", "custom cycle/threshold ignored");
        // Simulate two caravans reaching a single crossing on the next scheduled boundary.
        var roads = sim.Market.Roads;
        roads.Progress!.Cross("mittelfeld", "ostheim", 10);
        Check(Edge(sim,"mittelfeld","ostheim").Offroad, "early custom opening");
        roads.Progress.Cross("ostheim", "mittelfeld", 10);
        roads.Progress.CheckDay(10);
        Check(Edge(sim,"mittelfeld","ostheim").Tier == "dirt", "opening and promotion on the same day");
        roads.Progress.CheckDay(15);
        Check(Edge(sim,"mittelfeld","ostheim").Tier == "gravel", "first post-opening check skipped");
        Console.WriteLine("PASS R2 bad rules rejected, custom cycle/thresholds, opening skips same-day promotion");
    }

    public static void Inflow(Balance live)
    {
        var rules = Quiet(live) with { Processing = [], Population = live.Population with { Growth = null } };
        var cold = rules with { PriceModel = rules.PriceModel with { WarmupDays = 0 } };
        const string city = "kornfeld", grain = "P|kornfeld|grain", barley = "P|kornfeld|barley";
        var market = new Market(cold);
        var targets = market.ExportStock();
        var stock = new Dictionary<string, double>(targets);
        stock[grain] -= 10;
        stock[barley] += 20;
        stock["R|" + grain] = .5;
        stock["RD|" + grain] = 1;
        market.ImportStock(stock);
        var rate = market.FlowRate(city);
        Check(rate > 0 && targets[grain] > 10, "NPC fixture");
        market.AdvanceDay();
        Near(market.Roads.Progress!.Gauge(city), 10 * rate * .5 * .01, "R2 positive flow only with recovery multiplier");

        // At equilibrium a steady inflow can exactly replace the daily need. Skipping an unchanged
        // stock update must not lose that flow. Compare against an independent cold target table.
        var warm = new Market(rules);
        var keys = targets.Keys.Where(k => k.Contains("|tiel|") && k[1] == '|').ToArray();
        double total = 0;
        Check(keys.Length > 0 && rules.PriceModel.WarmupDays > 0 && rules.Cities.Keys.All(c => warm.Roads.Progress!.Gauge(c) == 0),
            "warmup must never count");
        for (int day = 1; day <= 15; day++)
        {
            var before = warm.ExportStock();
            total += keys.Sum(k => Math.Max(0, targets[k] - before[k])) * warm.FlowRate("tiel") * .01;
            warm.AdvanceDay(offline: true);
            Near(warm.Roads.Progress!.Gauge("tiel"), total, $"cached positive inflow day {day}");
        }
        Check(total > 0, "no inflow in fixed-point test");
        Console.WriteLine($"PASS R2 NPC 10 × {rate} × .5 × .01 = {market.Roads.Progress.Gauge(city):R}; outflow and warmup excluded; 15 daily sums incl. equilibrium {total:R}");
    }

    static Simulation SeedGauges(Simulation sim, params (string City, double Points)[] entries)
    {
        var save = JsonNode.Parse(sim.Save())!;
        foreach (var (city, points) in entries) save["RoadProgress"]!["Gauges"]![city] = points;
        return Simulation.Load(sim.Rules, save.ToJsonString());
    }

    public static void Promotion(Balance live)
    {
        var p = live.Travel.Progression!;
        Check(p is { CheckDays: 30, OpenPassages: 30, Gravel: 40000, Paved: 200000, Imperial: 1000000,
            OrdinaryPoints: 1, MaterialPoints: 5, NpcPoints: .01 }, "progression data");
        var rules = Timed(live) with { Travel = live.Travel with { Progression = p with { NpcPoints = 0 } } };
        const string a = "kornfeld", b = "mittelfeld", c = "ostheim";
        var traveler = new Simulation(rules, a);
        Check(traveler.Trade("grain", true, 2).Allowed && traveler.BeginDirectTravel(b), "import departure");
        traveler.CatchUp(8);
        var sim = SeedGauges(traveler, (a, 20000), (b, 19999));
        Check(sim.Trade("grain", false, 1, allowLoss: true).Allowed, "first imported sale");
        Near(sim.Market.Roads.Progress!.Gauge(b), 20000, "first sale to destination");
        sim.CatchUp(22);
        Check(sim.Day == 30 && Edge(sim, a, b).Tier == "dirt", "strict threshold at 40000");
        Check(sim.Trade("grain", false, 1, allowLoss: true).Allowed, "second imported sale");
        sim.CatchUp(29);
        Check(sim.Day == 59 && Edge(sim,a,b).Tier == "dirt" && sim.BeginDirectTravel(a), "no check on day 59");
        var loaded = RoundTrip(sim);
        var updates = new List<RoadUpgrade>();
        loaded.Market.Roads.Upgraded += updates.Add;
        loaded.AdvanceDay();
        sim.CatchUp(1);
        Check(sim.Save() == loaded.Save() && loaded.Day == 60 && Edge(loaded,a,b).Tier == "gravel" &&
            loaded.TravelRate == 1.25 && loaded.LegKmElapsed == 25 && updates.Single() == new RoadUpgrade(60, b, a, "gravel"),
            "sum over 40000 at next check, active journey and replay");
        Check(Edge(sim,b,"tiel").Tier == "dirt" && Edge(sim,b,c).Offroad, "local sum and unbuilt exception");
        Console.WriteLine("PASS R2 sale + shared endpoints: 40000 stays dirt, 40001 at next check -> gravel, loaded in-flight speed");

        var quiet = new Simulation(rules, b);
        var high = SeedGauges(quiet, (b, 1000001));
        var changes = new List<RoadUpgrade>();
        high.Market.Roads.Upgraded += changes.Add;
        high.CatchUp(120);
        Check(changes.Where(e => e.A == b && e.B == a).Select(e => (e.Day, e.Tier))
            .SequenceEqual([(30,"gravel"), (60,"paved"), (90,"imperial")]), "one grade per check");
        Check(Edge(high,b,"tiel").Tier == "imperial" && Edge(high,b,c).Offroad &&
              high.Market.Roads.Progress!.Gauge(b) == 1000001 && Edge(quiet,b,a).Tier == "dirt", "fan-out, no reset/cap or cross-world leak");
        foreach (var (points, tier) in new[] { (200000,"gravel"), (200001,"paved"), (1000000,"paved") })
        {
            var boundary = SeedGauges(quiet, (b, points));
            boundary.CatchUp(90);
            Check(Edge(boundary,b,a).Tier == tier, $"upper threshold {points}");
        }
        var war = SeedGauges(new Simulation(rules, a), ("tamast", 1000001));
        Check(war.Market.TryStartTension("tiel_empire", "morkia"), "war fixture");
        war.CatchUp(91);
        Check(war.Market.PhaseBetween("tiel_empire", "morkia") == WarPhase.War && Edge(war,a,"tamast").Tier == "imperial", "wartime promotion");
        war.CatchUp(600);
        Check(war.Day == 691 && Edge(war,a,"tamast").Tier == "imperial", "disuse/war cannot reduce tiers");
        Console.WriteLine("PASS R2 cumulative fan-out in small town, unbuilt exclusion, strict upper thresholds, one tier per 30 days, war and disuse");
    }

    public static void Opening(Balance live)
    {
        // Check both the isolated change (no other upgrades) and a live NPC economy, where restoring
        // previously upgraded roads itself increments the world's rendering revision before arrival.
        Opening(live with { Travel = live.Travel with { Progression = live.Travel.Progression! with { NpcPoints = 0 } } }, true);
        Opening(live, false);
    }

    static void Opening(Balance live, bool isolated)
    {
        const string a = "mittelfeld", b = "ostheim";
        var sim = new Simulation(Timed(live), a, 77);
        var km = Edge(sim, a, b).Km;
        for (int i = 1; i <= 30; i++)
        {
            var target = sim.CityId == a ? b : a;
            Check(sim.BeginDirectTravel(target), $"crossing {i}");
            sim.AdvanceTime(km / 12.5 - .01);
            Check(sim.Destination == target && Edge(sim,a,b).Offroad, $"premature opening on trip {i}");
            if (i == 30) sim = RoundTrip(sim);
            var revision = sim.RoadRevision;
            sim.AdvanceTime(.02);
            Check(sim.RoadRevision == revision + (i == 30 ? 1 : 0), $"unexpected change at crossing {i}");
            Check(sim.CityId == target && sim.Destination == null, $"arrival {i}");
            Check(Edge(sim,a,b).Tier == (i == 30 ? "dirt" : "none"), $"R2 wrong road after completed passage {i}");
        }
        if (isolated) Check(sim.RoadRevision == 1, "unexpected change without NPCs");
        Check(Edge(sim,a,b).Km == km && sim.BeginDirectTravel(b) && sim.TravelRate == 1,
            "new road did not keep length / use dirt rate");
        Console.WriteLine($"PASS R2 30th completed crossing opens dirt immediately; both directions, mid-trip save, km and rate; isolated={isolated}");
    }
}
