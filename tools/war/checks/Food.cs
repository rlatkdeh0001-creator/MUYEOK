using System.Text.Json;
using Muyeok.Core;

static partial class WarChecks
{
    static void Days(Market m, int n) { for (var i = 0; i < n; i++) m.AdvanceDay(); }
    static Balance Fixed(Balance b) => b with {
        Population = b.Population with { Growth = null }, Rivals = [], RivalMeet = null,
        Player = b.Player with { StartingCash = 1_000_000m }
    };

    static void Boundaries(Balance live)
    {
        var b = Fixed(live) with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 1 } };
        var m = new Market(b, 7);
        Check(m.RealmThreshold(Empire) == 3700 && m.RealmThreshold(West) == 500 && m.RealmThreshold(South) == 200,
            "all 28 cities, including food producers");
        m.DeliverFood("kornfeld", 3699);
        m.DeliverFood("lamarche", 500);
        m.DeliverFood("tamast", 400);
        m.AdvanceDay();
        Check(m.ExportWars() == null, "one short despite two ready neighbours");
        m.DeliverFood("tiel", 1);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ A: West, B: Empire, Phase: WarPhase.Tension }], "min ratio tie at 1 uses ordinal id");
        Console.WriteLine("PASS exact equality, sum across cities, ordinal tie, no reuse of busy realm");
        Check(!m.DeliverFood("sandburg", 3) && m.FoodGauge("sandburg") == 3 && m.RealmFood(Empire) == 3700,
            "country freezes even for inland sale; city still gets credit");
        Check(m.DeliverFood("tamast", 2), "another realm remains eligible");
        Days(m, 90);
        Check(m.PhaseBetween(Empire, West) == WarPhase.War && !m.DeliverFood("lamarche", 5), "day 90 war");
        Days(m, 359);
        Check(m.RealmFood(West) == 500 && m.RealmFood(Empire) == 3700 && m.WarBetween(West, Empire)!.DaysLeft == 1,
            "both filled through war day 360");
        m.AdvanceDay();
        Check(m.RealmFood(Empire) == 0 && m.RealmFood(West) == 0 && m.RealmFood(South) == 402 &&
            m.WarBetween(Empire, West) is { Phase: WarPhase.Postwar, DaysLeft: 60 }, "both reset on transition into postwar");
        Days(m, 59);
        Check(!m.DeliverFood("lamarche", 500) && m.RealmFood(West) == 0 && m.FoodGauge("lamarche") == 1005,
            "no buildup through last postwar day");
        m.AdvanceDay();
        Check(m.DeliverFood("tiel", 7400) && m.DeliverFood("lamarche", 501), "eligible again on first day of peace");
        m.AdvanceDay();
        Check(m.ExportWars() is [{ A: South, B: Empire, Phase: WarPhase.Tension }], "higher lower fraction wins despite id and units");
        Console.WriteLine("PASS W1 stages, no credit in any busy phase, reset both on war end, higher minimum first");
    }

    static void Sales(Balance live)
    {
        var b = live with { Rivals = [live.Rivals.Single() with { StartCity = "lamarche" }] };
        var state = JsonSerializer.Deserialize<SaveData>(new Simulation(b, "kornfeld").Save())!;
        state.Cargo.Add(new("grain", "kornfeld", 0, 1m));
        state.Cargo.Add(new("wood", "lamarche", 0, 1m));
        for (var i = 0; i < 3; i++) state.Cargo.Add(new("barley", "mittelfeld", 0, 1m));
        state.Rivals!.Single().State.Cargo.Add(new("grain", "kornfeld", 0, 1m));
        var world = Simulation.Load(b, JsonSerializer.Serialize(state));
        var rival = world.Rivals.Single().Sim;
        var m = world.Market;
        var stock = m.ExportStock();
        stock["W|kornfeld|barley"] += m.WorkshopShortage("kornfeld", "barley") - 1.5;
        m.ImportStock(stock);
        List<(string Actor, string City, int Units, bool Added)> credits = [];
        world.FoodDelivered += (c, n, a) => credits.Add(("player", c, n, a));
        rival.FoodDelivered += (c, n, a) => credits.Add(("rival", c, n, a));
        Check(world.Trade("grain", false, 1, true).Allowed && world.Trade("wood", false, 1).Allowed,
            "execute local return and nonfood");
        Check(world.Quote("barley", false, 3, true).Allowed && !world.Trade("barley", false, 4, true).Allowed &&
            m.RealmFood(Empire) == 0 && credits.Count == 0, "no local, nonfood, quote, refused trade");
        Check(world.Trade("barley", false, 3, true).Units == 3 && m.FoodGauge("kornfeld") == 2 && m.RealmFood(Empire) == 2,
            "one workshop, two households only");
        Check(rival.Trade("grain", false, 1, true).Units == 1 && m.FoodGauge("lamarche") == 1 && m.RealmFood(West) == 1 &&
            credits.SequenceEqual([("player", "kornfeld", 2, true), ("rival", "lamarche", 1, true)]), "rival to destination realm");
        Days(m, 30);
        Check(m.RealmFood(West) == 1 && m.RealmFood(Empire) == 2 && credits.Count == 2, "no NPC credit");
        Console.WriteLine("PASS actual player and rival settlement, split workshop, local, refusals, quote, NPC excluded");

        m = new Market(live);
        m.SetPopulation("tamast", 9999);
        var old = m.RealmThreshold(South);
        var n = (int)Math.Ceiling(m.FoodGaugeGoal("tamast"));
        m.DeliverFood("tamast", n);
        Days(m, 29);
        m.ImportFulfillment(new() { ["tamast"] = 1 });
        m.AdvanceDay();
        Check(m.Population("tamast") >= 10000 && m.FoodGauge("tamast") == 0 && m.RealmFood(South) == n &&
            m.RealmThreshold(South) > old, "tier reset must preserve food while updating threshold");
        Console.WriteLine("PASS actual population tier reset independent of realm food; threshold follows new need");
    }
}
