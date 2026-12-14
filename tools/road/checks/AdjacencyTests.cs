using System.Text.Json.Nodes;
using Muyeok.Core;

internal static class AdjacencyTests
{
    const string West = "aquitania", South = "morkia", Empire = "tiel_empire";

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("R2 adjacency: " + reason);
    }

    public static void Run(Balance live)
    {
        var rules = live with { Rivals = [], Rumors = live.Rumors with { Threshold = -1, CapitalWorldChance = 0 } };
        NewBorder(rules);
        BorderNews(rules);
        Neighbors(rules);
        Fronts(rules);
    }

    static void NewBorder(Balance live)
    {
        const string a = "beaumarche", b = "tamast";
        var rules = live with {
            Player = live.Player with { StartingCash = 1_000_000m },
            Encounters = live.Encounters with { ChancePerDay = new() },
            Supply = live.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 }
        };
        var sim = new Simulation(rules, a, 2026);
        for (int i = 1; i <= 30; i++)
        {
            Check(!sim.Market.NeighborRealms(South).Contains(West), "premature connection");
            var dest = i % 2 == 1 ? b : a;
            Check(sim.BeginDirectTravel(dest), "missing crossing");
            sim.AdvanceTime(sim.RemainingTravelDays + 1e-6);
            Check(sim.Destination == null && sim.CityId == dest, "incomplete crossing");
        }
        foreach (var world in new[] { sim, Simulation.Load(rules, sim.Save()) })
        {
            Check(world.Market.NeighborRealms(South).Contains(West) && world.Market.NeighborRealms(West).Contains(South), "natural border");
            Check(world.RumorPool().Any(r => r.Place == b && r.Kind is "shortage" or "glut"), "missing new neighbor price");
            Check(world.Market.TryStartTension(South, West) && world.Market.WarBetween(West, South)!.FrontCities.SequenceEqual([a,b]), "new front");
        }
        Console.WriteLine("PASS R2 adjacency: 30 actual crossings open both realms, price rumors and front cities immediately and after load");
    }

    static void BorderNews(Balance rules)
    {
        var sim = new Simulation(rules, "beaumarche");
        sim.Market.StartEvent(South, "plague", 5);
        // Test-only blockades aren't serialized; reapply them to the restored market.
        void BlockOldRoads()
        {
            sim.Market.SetRoadState("beaumarche", "weidenfeld", "blocked");
            sim.Market.SetRoadState("tamast", "kornfeld", "blocked");
        }
        var rate = rules.PriceModel.BackgroundTradeRate;
        var southRate = rate * rules.PriceModel.Events!.Events["plague"].FlowMult;
        void Border(bool open)
        {
            var rumors = sim.RumorPool();
            Check(rumors.Any(r => r.Kind == "event" && r.Place == South && r.Subject == "plague") == open, "border event");
            var prices = rumors.Where(r => r.Kind is "shortage" or "glut").Select(r => r.Place).ToHashSet();
            Check(prices.SetEquals(open ? ["weidenfeld", "lamarche", "tamast"] : ["weidenfeld", "lamarche"]), "price neighbors");
            Check(Math.Abs(sim.Market.FlowRate("beaumarche") - (open ? rate * 2 / 3 : rate / 2)) < 1e-12 &&
                  Math.Abs(sim.Market.FlowRate("tamast") - (open ? southRate / 2 : 0)) < 1e-12, "cached flow at both ends");
        }
        BlockOldRoads();
        Border(false);
        foreach (var step in new[] { 1, 1, -1 })
        {
            Check(sim.DebugRoadTier("tamast", "beaumarche", step), "open or change tier");
            Border(true);
        }
        sim = Simulation.Load(rules, sim.Save());
        BlockOldRoads();
        Border(true);
        Check(sim.DebugRoadTier("beaumarche", "tamast", -1), "close");
        Border(false);
        Console.WriteLine("PASS R2 adjacency: inn events, prices and cached NPC flow across both tier boundaries");
    }

    static void Neighbors(Balance rules)
    {
        // Guarantee a first-day roll only for direct neighbors of the infected realm.
        var events = rules.PriceModel.Events!;
        var plague = events.Events["plague"] with { ChancePerYear = 0,
            ChanceIf = new() { ["neighbor_plague"] = rules.Time.GameDaysPerMonth * 12 } };
        var sim = new Simulation(rules with { PriceModel = rules.PriceModel with {
            Events = events with { Events = new() { ["plague"] = plague } } } }, "beaumarche");
        sim.Market.StartEvent(South, "plague", 5);
        void Verify(Simulation world, bool open)
        {
            var market = world.Market;
            Check(market.NeighborRealms(West).Contains(South) == open &&
                  market.NeighborRealms(South).Contains(West) == open, "realm neighbors");
            market.AdvanceDay();
            Check(market.ActiveEvents.ContainsKey((West, "plague")) == open, "neighbor event cache");
            Check(market.TryStartTension(South, West) == open, "war eligibility");
            if (open) Check(market.WarBetween(West, South)!.FrontCities.SequenceEqual(["beaumarche", "tamast"]), "new border");
        }
        Check(!sim.Market.TryStartTension(West, South), "unbuilt crossing");
        Check(sim.DebugRoadTier("beaumarche", "tamast", 1), "new border");
        var saved = sim.Save();
        Verify(sim, true);
        Verify(Simulation.Load(sim.Rules, saved), true);
        var loaded = Simulation.Load(sim.Rules, saved);
        Check(loaded.DebugRoadTier("tamast", "beaumarche", -1), "remove border");
        Verify(loaded, false);
        Console.WriteLine("PASS R2 adjacency: realm neighbors, event cache and war eligibility on open, load and close");
    }

    static void Fronts(Balance rules)
    {
        var sim = new Simulation(rules with { Player = rules.Player with { StartingCash = 100_000_000m },
            Travel = rules.Travel with { Progression = rules.Travel.Progression! with { NpcPoints = 0 } } }, "tiel", 7);
        var market = sim.Market;
        Check(market.TryStartTension(Empire, South), "southern tension");
        sim.CatchUp(rules.WarCycle!.TensionDays);
        var original = market.WarBetween(Empire, South)!;
        Check(original.Phase == WarPhase.War && original.FrontCities.SequenceEqual(["kornfeld", "tamast"]), "survey front");
        var before = market.RngState;
        void Verify(params string[] cities)
        {
            var war = market.WarBetween(Empire, South)!;
            Check(war.Phase == WarPhase.War && war.DaysLeft == original.DaysLeft && market.RngState == before &&
                  war.FrontCities.SequenceEqual(cities), "live war front without rolling or restarting");
            var saved = sim.Save();
            var loaded = Simulation.Load(sim.Rules, saved);
            Check(loaded.Save() == saved, "war save/load/save");
            foreach (var city in new[] { "lerchenfeld", "kornfeld", "tamast" })
            {
                var state = cities.Contains(city) ? "war_front" : "peace";
                Check(market.WarStateOf(city) == state && loaded.Market.WarStateOf(city) == state, $"front state {city}");
            }
            // R1 v4 recorded the original surveyed fronts even after a debug edit.
            var old = JsonNode.Parse(saved)!;
            var record = old["Wars"]![0]!;
            record["FrontCities"] = new JsonArray("kornfeld", "tamast");
            bool rejected = false;
            try { Simulation.Load(sim.Rules, old.ToJsonString()); }
            catch (InvalidDataException) { rejected = true; }
            Check(rejected, "accepted stale survey front in R2 save");
            Check(old.AsObject().Remove("RoadProgress"), "R2 root progress");
            Check(Simulation.Load(sim.Rules, old.ToJsonString()).Save() == saved, "R1 front migration");
            record["FrontCities"] = new JsonArray("tiel", "tamast");
            try { Simulation.Load(sim.Rules, old.ToJsonString()); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("R2 adjacency: accepted an unrelated front");
        }
        Check(sim.DebugRoadTier("tamast", "lerchenfeld", 1), "open extra front");
        Verify("kornfeld", "lerchenfeld", "tamast");
        Check(sim.DebugRoadTier("kornfeld", "tamast", -1), "close surveyed front");
        Verify("lerchenfeld", "tamast");
        Check(sim.DebugRoadTier("lerchenfeld", "tamast", -1), "close last front");
        Verify();
        Console.WriteLine("PASS R2 adjacency: active fronts, restored states, R1 v4 migration and malformed front rejection");
    }
}
