using Muyeok.Core;

// Run the historical two-ready suite with the archived 23d7efa build, not as a live mode.
static class OneSide
{
    static int Main(string[] args)
    {
        try { WarChecks.Unilateral(args.Single()); return 0; }
        catch (Exception e) { Console.Error.WriteLine($"FAIL unilateral W2: {e}"); return 1; }
    }
}

static partial class WarChecks
{
    internal static void Unilateral(string file)
    {
        var live = Balance.Load(file);
        Check(live.WarCycle is { Auto: false }, "release auto disabled");
        var b = live with { WarCycle = live.WarCycle! with { Auto = true } };
        var rules = Fixed(b) with { WarCycle = b.WarCycle! with { GaugeThresholdDays = 1, NpcGaugeShare = 0 } };
        var market = new Market(rules, 7);
        market.DeliverFood("tiel", 3700);
        market.DeliverFood("lamarche", 450);
        Check(market.ExportWars() == null, "no start on sale");
        market.AdvanceDay();
        Check(market.WarBetween(South, Empire) is { Phase: WarPhase.Tension, DaysLeft: 90 },
            "one full attacker must choose the empty neighbour");
        Console.WriteLine("PASS one ready realm, least filled neighbour, daily start");
        Opening(rules);
        Npc(b, file);
        Matching(rules);
        Exact(rules);
        Settings(file, b.WarCycle!);
        NpcBoundaries(b);
        Effects(rules);
        RangeTests(file, b);
        Integrity(b);
        NpcDaily(b);
        // Disable NPC credit only in the unchanged merchant-only fixtures, not in deployment.
        var isolated = b with { WarCycle = b.WarCycle! with { NpcGaugeShare = 0 } };
        Sales(isolated);
        Rumors(isolated);
        Storage(live, b);
        ReplayCases(b);
        ForeignFood(isolated);
    }
}
