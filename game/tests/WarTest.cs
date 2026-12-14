using Muyeok.Core;

internal static class WarTest
{
    private const string Empire = "tiel_empire", West = "aquitania", South = "morkia";

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    public static void Run(Balance rules)
    {
        Check(rules.WarCycle is { TensionDays: 90, WarDays: 360, PostwarDays: 60, Auto: false }, "W1 approved settings");
        var market = new Market(rules, 7);
        Check(!market.TryStartTension(West, South) && !market.TryStartTension(Empire, Empire)
            && !market.TryStartTension(Empire, "abus") && !market.TryStartTension("unknown", West), "Only direct neighbours");
        Check(market.PhaseBetween(West, South) == WarPhase.Peace && !market.EnemiesOf(Empire).Any(), "No implicit war");
        Check(market.TryStartTension(West, Empire) && !market.TryStartTension(Empire, West), "One symmetric record per pair");
        Check(market.TryStartTension(Empire, South), "Empire can fight on both borders");
        Check(market.WarBetween(Empire, West) is { Phase: WarPhase.Tension, DaysLeft: 90 } west
            && west.FrontCities.SequenceEqual(new[] { "beaumarche", "eisenburg", "kornfeld", "lamarche", "montroche", "tiel", "weidenfeld" }), "All five western roads, no duplicate cities");
        Check(market.WarBetween(South, Empire)!.FrontCities.SequenceEqual(new[] { "kornfeld", "tamast" }), "Southern road");
        Check(market.EnemiesOf(Empire).SequenceEqual(new[] { West, South }) && market.EnemiesOf(West).SequenceEqual(new[] { Empire })
            && market.EnemiesOf(South).SequenceEqual(new[] { Empire }) && !market.AlliesOf(Empire).Any(), "Pair-specific enemies and empty alliances");
        Check(market.WarStateOf("kornfeld") == "tension" && market.WarStateOf("sandburg") == "peace", "Only border cities tense");
        Console.WriteLine("PASS 41 War records: neighbours only, symmetric, simultaneous fronts, enemies and empty alliances.");

        static void Step(Market m, int days) { for (int i = 0; i < days; i++) m.AdvanceDay(); }
        Step(market, 89);
        Check(market.WarBetween(Empire, West) is { Phase: WarPhase.Tension, DaysLeft: 1 }
            && !market.ActiveEvents.ContainsKey((Empire, "war")), "Day 89: last day of tension");
        Step(market, 1);
        Check(market.WarBetween(Empire, South) is { Phase: WarPhase.War, DaysLeft: 360 }
            && market.PhaseBetween(West, Empire) == WarPhase.War && market.EnemiesOf(Empire).Length == 2,
            "Day 90: both wars start");
        foreach (var realm in new[] { West, Empire, South })
            Check(market.ActiveEvents.ContainsKey((realm, "war")) && market.History.Count(h => h.Realm == realm && h.Event == "war") == 1,
                "Each realm gets one national event");
        Check(market.WarStateOf("tiel") == "war_front" && market.WarStateOf("sandburg") == "peace", "War does not turn inland cities into fronts");
        Step(market, 359);
        Check(market.WarBetween(West, Empire) is { Phase: WarPhase.War, DaysLeft: 1 }, "Day 449");
        Step(market, 1);
        Check(market.WarBetween(Empire, West) is { Phase: WarPhase.Postwar, DaysLeft: 60 }
            && market.WarStateOf("tamast") == "postwar" && !market.EnemiesOf(Empire).Any()
            && !market.TryStartTension(Empire, South) && !market.ActiveEvents.ContainsKey((Empire, "war"))
            && market.ActiveEvents[(Empire, "postwar")].Left == 60, "Day 450: rebuilding, no enemies");
        Step(market, 59);
        Check(market.WarBetween(South, Empire) is { Phase: WarPhase.Postwar, DaysLeft: 1 }, "Day 509");
        Step(market, 1);
        Check(market.PhaseBetween(Empire, South) == WarPhase.Peace && market.WarBetween(Empire, West) is null
            && market.WarStateOf("kornfeld") == "peace" && !market.ActiveEvents.ContainsKey((Empire, "postwar"))
            && market.TryStartTension(Empire, West), "Day 510: cleared and restartable");
        Console.WriteLine("PASS 42 Cycle: days 89/90, 449/450, 509/510; entire-realm war and rebuilding events.");

        var staggered = new Market(rules, 7);
        Check(staggered.TryStartTension(Empire, West), "Start west");
        Step(staggered, 400);
        Check(staggered.TryStartTension(Empire, South) && staggered.WarStateOf("kornfeld") == "war_front", "War beats tension");
        Step(staggered, 50);
        Check(staggered.WarStateOf("kornfeld") == "tension" && staggered.WarStateOf("tiel") == "postwar"
            && staggered.EnemiesOf(Empire).SequenceEqual(new[] { South }), "Tension beats postwar");
        Step(staggered, 60);
        Check(staggered.WarStateOf("kornfeld") == "war_front" && staggered.WarStateOf("tiel") == "peace", "Remaining war survives cleanup");
        var overlap = new Market(rules, 7);
        Check(overlap.TryStartTension(Empire, South), "Start south");
        Step(overlap, 30);
        Check(overlap.TryStartTension(Empire, West), "Start west after south");
        Step(overlap, 420);
        Check(overlap.ActiveEvents.ContainsKey((Empire, "war")) && !overlap.ActiveEvents.ContainsKey((Empire, "postwar"))
            && overlap.ActiveEvents.ContainsKey((South, "postwar")) && overlap.WarStateOf("kornfeld") == "war_front",
            "Empire stays at war while either front remains");
        Console.WriteLine("PASS 43 Shared fronts: war > tension > rebuilding, last war controls national transition.");

        var world = new Simulation(rules with { Player = rules.Player with { StartingCash = 100_000_000m } }, "tiel", 7);
        var old = world.Save();
        Check(!old.Contains("\"Wars\"") && Simulation.IsCurrentSave(old), "No schema noise for legacy saves");
        var peaceful = Simulation.Load(world.Rules, old);
        Check(peaceful.Save() == old && !peaceful.Market.EnemiesOf(West).Any(), "Legacy save loads unchanged");
        peaceful.CatchUp(510);
        Check(peaceful.Day == 510 && !peaceful.Save().Contains("\"Wars\"") && !peaceful.Market.History.Any(h => h.Event == "war"),
            "No automatic war");
        Check(world.Market.TryStartTension(West, Empire) && world.Market.TryStartTension(Empire, South), "Two records to save");
        foreach (var (day, phase, left, state) in new[] {
            (89, WarPhase.Tension, 1, "tension"), (449, WarPhase.War, 1, "war_front"), (509, WarPhase.Postwar, 1, "postwar") })
        {
            world.CatchUp(day - world.Day);
            var saved = world.Save();
            var restored = Simulation.Load(world.Rules, saved);
            Check(restored.Day == day && restored.Market.PhaseBetween(Empire, West) == phase
                && restored.Market.WarBetween(South, Empire)?.DaysLeft == left && restored.Market.WarStateOf("kornfeld") == state,
                $"Restored pairs and city states on day {day}");
            Check(saved == restored.Save() && saved.Split("\"Wars\":").Length == 2, "Only one shared market stores wars");
            world.CatchUp(1);
            restored.CatchUp(1);
            Check(world.Save() == restored.Save(), $"Identical continuation through transition from day {day}");
        }
        Check(!world.Save().Contains("\"Wars\"") && world.Market.WarStateOf("tiel") == "peace", "No expired records");
        var afterPeace = Simulation.Load(world.Rules, world.Save());
        Check(world.Save() == afterPeace.Save(), "Day 510: settled market order survives after records expire");
        world.CatchUp(1);
        afterPeace.CatchUp(1);
        Check(world.Save() == afterPeace.Save(), "Continuation after peace");
        Console.WriteLine("PASS 44 Save: legacy v3 unchanged, no auto-start, two records on days 89/449/509, exact offline continuation through day 511.");
    }
}
