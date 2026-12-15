using System.Text.Json;
using Muyeok.Core;

static partial class WorkshopChecks
{
    static WorkshopSupplySave Single(Simulation s) => State(s).WorkshopSupply!.Single();

    static void History(Balance b)
    {
        var rules = b.WorkshopNpcSupply!;
        Require(rules == new WorkshopNpcRules(0.25, 30, 1, 0.5, 30), "live keys");
        var start = new Simulation(b with { Player = b.Player with { CargoCapacity = 100 } }, "waldheim");
        var s = WithGoods(start, "silica", 33, "seeheim");
        Near(s.Market.WorkshopDemand("waldheim", "silica"), 30, "daily silica");
        Require(s.Trade("silica", false, 1).Units == 1 && s.Trade("silica", false, 28).Units == 28, "split sale");
        Require(Single(s) is { Fulfilled: false, Recent: [{ Day: 0, Units: 29 }] }, "one record per day, below 100%");
        s.CatchUp(29);
        Require(s.Trade("silica", false, 1).Allowed && Single(s) is { Fulfilled: true, LastDay: 29, Recent.Length: 2 },
            "day 0 still in window on day 29");
        s.AdvanceDay();
        Require(Single(s) is { Fulfilled: true, Recent: [{ Day: 29, Units: 1 }] }, "expired volume does not cancel displacement");
        s.Market.SetPopulation("waldheim", 400);
        var saved = s.Save();
        var copy = Simulation.Load(s.Rules, saved);
        Require(copy.Save() == saved && Single(copy).Fulfilled, "growth rebuild and save");
        s.CatchUp(28); copy.AdvanceTime(28);
        Require(s.Day == 58 && s.Save() == copy.Save() && Single(s).Fulfilled, "day 58");
        Near(s.Market.SellStock("waldheim", "silica"), 0, "off before day 59");
        s.AdvanceDay();
        Require(!Single(s).Fulfilled && Single(s).Recent.Length == 0, "empty history after revival");
        Near(s.Market.SellStock("waldheim", "silica"), 0.5 * s.Market.WorkshopDemand("waldheim", "silica"), "new demand");
        var revived = Simulation.Load(s.Rules, s.Save());
        s.CatchUp(7); revived.AdvanceTime(7);
        Require(s.Save() == revived.Save(), "minimum persisted");
        Console.WriteLine("PASS rolling day 29/30, threshold, latched off, growth, minimum on day 59 and v4 replay");

        var custom = b with { WorkshopNpcSupply = rules with { SupplyDays = 2, ReviveDays = 5,
            FulfillmentShare = 0.5, InflowMult = 0.125, ReviveShare = 0.2 } };
        var t = WithGoods(new Simulation(custom, "waldheim"), "silica", 30, "seeheim");
        Require(t.Trade("silica", false, 14).Allowed, "custom delivery");
        t.CatchUp(2);
        Require(t.Trade("silica", false, 1).Allowed && !Single(t).Fulfilled, "expired quantity excluded");
        Require(t.Trade("silica", false, 14).Allowed && Single(t).Fulfilled, "custom threshold reached");
        t.CatchUp(4);
        Near(t.Market.SellStock("waldheim", "silica"), 0, "quiet until custom cooldown");
        Require(Single(t).Fulfilled && Single(t).Recent.Length == 0, "window shorter than cooldown");
        var u = Simulation.Load(t.Rules, t.Save());
        u.AdvanceDay();
        Near(u.Market.SellStock("waldheim", "silica"), 6, "custom minimum");
        Near(u.Market.SellStock("tiel", "glass"), 0.3 * u.Market.WorkshopDemand("tiel", "glass"), "custom multiplier");
        Console.WriteLine("PASS changed five keys, rolling expiry, same-day split, independent cooldown");
    }

    static void Actors(Balance live)
    {
        var b = Quiet(live) with { Rivals = [live.Rivals.Single() with { StartCity = "tiel" }] };
        var state = State(new Simulation(b, "tiel"));
        state.Rivals!.Single().State.Cargo.Add(new("glass", "waldheim", 0, 1m));
        var world = Simulation.Load(b, JsonSerializer.Serialize(state));
        Require(world.Rivals.Single().Sim.Trade("glass", false, 1).Units == 1, "rival sale");
        Require(State(world).WorkshopSupply == null, "rival not player");
        world.Market.AdvanceDay();
        Near(world.Market.SellStock("tiel", "glass"), 0.6 * world.Market.WorkshopDemand("tiel", "glass"), "rival leaves NPC active");
        Console.WriteLine("PASS actual rival sale goes into stock without suppressing NPCs");

        var m = new Simulation(Quiet(live), "kornfeld");
        var market = m.Market;
        var limit = market.WorkshopShortage("kornfeld", "barley");
        var stock = market.ExportStock();
        stock["W|kornfeld|barley"] = limit - 1.5;
        market.ImportStock(stock);
        m = WithGoods(m, "barley", 4, "mittelfeld");
        Require(m.Trade("barley", false, 3, allowLoss: true).Units == 3, "spill sale");
        Require(Single(m).Recent.Single().Units == 1 && m.Market.FoodGauge("kornfeld") == 2, "one for workshop, two household");
        Require(m.Trade("barley", false, 1, allowLoss: true).Allowed && Single(m).Recent.Single().Units == 1 &&
            m.Market.FoodGauge("kornfeld") == 3, "household-only sale must not refresh history");
        Near(m.Market.Roads.Progress!.Gauge("kornfeld"), 4, "ordinary sale points unaffected");
        m.AdvanceDay();
        Near(m.Market.SellStock("sandburg", "barley"), 0.6 * m.Market.WorkshopDemand("sandburg", "barley"), "same input in another town");
        Console.WriteLine("PASS household overflow, same input elsewhere, split food gauge and original road points");
    }

    static void Controls(Balance b)
    {
        var old = new Market(b with { WorkshopNpcSupply = null });
        var reduced = new Market(b);
        var stock = old.ExportStock();
        foreach (var key in stock.Keys.Where(k => k.StartsWith("N|") || k.StartsWith("S|") || k.StartsWith("P|"))) stock[key] *= 0.5;
        old.ImportStock(stock); reduced.ImportStock(stock);
        old.AdvanceDay(); reduced.AdvanceDay();
        var pre = old.ExportStock(); var post = reduced.ExportStock();
        Require(pre.Keys.SequenceEqual(post.Keys), "same piles");
        foreach (var (key, v) in pre)
            Near(post[key], key.StartsWith("W|") ? v * 0.25 : v, $"flow {key}");
        foreach (var city in b.Cities.Keys)
        {
            var removed = pre.Where(kv => kv.Key.StartsWith($"W|{city}|")).Sum(kv => kv.Value - post[kv.Key]);
            Near(old.Roads.Progress!.Gauge(city) - reduced.Roads.Progress!.Gauge(city),
                removed * b.Travel.Progression!.NpcPoints, $"NPC road point delta {city}");
        }
        Console.WriteLine("PASS all other piles unchanged on first tick; gauge delta = actual removed imports x NPC points");
        var high = new Market(b);
        stock = high.ExportStock();
        var demand = high.WorkshopDemand("tiel", "glass");
        var target = demand * b.PriceModel.TargetDays;
        stock["W|tiel|glass"] = target + 2 * demand;
        high.ImportStock(stock); high.AdvanceDay();
        Near(high.SellStock("tiel", "glass"), target + demand * (1 - high.FlowRate("tiel")), "outflow not scaled");
        Console.WriteLine("PASS workshop surplus outflow unchanged");
    }

    static void Modifiers(Balance b)
    {
        var s = WithGoods(new Simulation(b, "tiel"), "glass", 1);
        Require(s.Trade("glass", false, 1).Allowed, "modifier sale");
        s.CatchUp(29);
        var stock = s.Market.ExportStock();
        stock["R|W|tiel|glass"] = 1.1; stock["RD|W|tiel|glass"] = 1;
        s.Market.ImportStock(stock); s.AdvanceDay();
        var daily = s.Market.WorkshopDemand("tiel", "glass");
        Near(s.Market.SellStock("tiel", "glass"), daily * 0.5, "post-recovery cap");
        s.Market.SetWarState("tiel", "war_front"); s.AdvanceDay();
        Near(s.Market.SellStock("tiel", "glass"), daily * 0.6 * b.BackgroundTrade.WarFactor["war_front"], "front rate below cap");
        foreach (var (a, z) in s.Market.CityRoads("tiel")) s.Market.SetRoadState(a, z, "blocked");
        s.AdvanceDay();
        Near(s.Market.SellStock("tiel", "glass"), 0, "no supply over blocked roads");
        Console.WriteLine("PASS recovery cap, war factor and closed roads");

        const int days = 7;
        var batch = b with { Schedule = new(true, days, 1) };
        var t = WithGoods(new Simulation(batch, "tiel"), "glass", 1);
        Require(t.Trade("glass", false, 1).Allowed, "batch sale");
        t.CatchUp(29);
        for (int i = 1; i <= days; i++)
        {
            t.AdvanceDay();
            if (t.Market.SellStock("tiel", "glass") == 0) continue;
            Near(t.Market.SellStock("tiel", "glass"), daily * 0.5 * i, "batch eligible days only");
            Console.WriteLine($"PASS batch pays {i} eligible days, no backfill");
            return;
        }
        throw new InvalidDataException("no batch revival");
    }
}
