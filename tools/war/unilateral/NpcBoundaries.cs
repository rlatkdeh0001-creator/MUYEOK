using Muyeok.Core;

static partial class WarChecks
{
    static void NpcBoundaries(Balance live)
    {
        var b = Fixed(live) with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 1, NpcGaugeShare = 0.1m } };
        var m = new Market(b, 7);
        // Mixed positive, outgoing, and zero flows. No credit for deficient producer/workshop piles.
        var stock = m.ExportStock();
        foreach (var c in b.Cities.Keys)
            stock[$"N|{c}|식료품"] = b.PriceModel.TargetDays * m.DailyNeed(c, "식료품") + 100;
        stock["P|kornfeld|grain"] = stock["W|kornfeld|barley"] = 0;
        stock["N|tamast|식료품"] -= 225;
        m.ImportStock(stock);
        m.DeliverFood("tamast", 199);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: South, AttackerFill: 1, DefenderFill: 0 } }] &&
            m.RealmFood(South) == 200 && m.RealmFood(West) == 0 && m.RealmFood(Empire) == 0,
            "only positive household import, same tick");
        Days(m, 449);
        Check(m.RealmFood(South) == 200 && m.RealmFood(Empire) == 0 && m.RealmFood(West) >= 500,
            "NPC freeze and waiting attacker");
        Days(m, 60);
        Check(m.RealmFood(South) == 0 && m.RealmFood(Empire) == 0 && m.PhaseBetween(South, Empire) == WarPhase.Postwar,
            "NPC freeze until postwar ends");
        m.AdvanceDay();
        Check(m.RealmFood(South) == 0 && m.RealmFood(Empire) == 0 &&
            m.ExportWars() is [{ Opening: { Attacker: West, Defender: Empire, DefenderFill: 0 } }], "last busy flow before release");
        m.AdvanceDay();
        Check(m.RealmFood(South) > 0 && m.FoodGauge("tamast") == 199, "peace resumes without retroactive feed");
        Console.WriteLine("PASS NPC same-day start, exclusions and freeze across all phases; first peace tick");

        var sim = new Simulation(b, "kornfeld", 7);
        var world = sim.Market;
        stock = world.ExportStock();
        stock["N|tamast|식료품"] = b.PriceModel.TargetDays * world.DailyNeed("tamast", "식료품") - 1;
        world.ImportStock(stock);
        sim.AdvanceDay();
        Check(world.RealmFood(South) == 0.008m, "fraction preserved");
        var save = sim.Save();
        var restored = Simulation.Load(b, save);
        Check(restored.Save() == save && restored.Market.RealmFood(South) == 0.008m, "fraction restored");
        for (var day = 0; day < 50; day++) sim.AdvanceDay();
        restored.CatchUp(50);
        Check(world.ExportWars() is [{ Phase: WarPhase.Tension, Opening: not null }] &&
            restored.Market.ExportWars() is [{ Phase: WarPhase.Tension, Opening: not null }],
            "NPC imports must start automatic tension in both live and offline play");
        Check(sim.Day == 51 && sim.Save() == restored.Save(), "NPC replay through actual start");
        Console.WriteLine("PASS fractional NPC save, live vs offline including automatic tension");

        // At a fixed point, NPC inflow exactly offsets demand. Include consecutive resting days.
        m = new Market(b, 7);
        Days(m, 2);
        Check(m.RealmFood(South) == 40 && m.FoodGauge("tamast") == 0, "fixed-point imports");
        var blocked = new Market(b, 7);
        blocked.SetRoadState("kornfeld", "tamast", "blocked");
        blocked.AdvanceDay();
        Check(blocked.RealmFood(South) == 0, "blocked roads");
        Console.WriteLine("PASS resting stock is not zero flow; blocked border is zero flow");
    }
}
