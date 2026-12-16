using Muyeok.Core;

static partial class WarChecks
{
    static void Rumors(Balance live)
    {
        var b = Fixed(live) with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 1 },
            Rumors = live.Rumors with { CapitalWorldChance = 1 } };
        Check(b.WarCycle.RumorFillRatio == 0.7, "release rumour threshold");
        foreach (var (city, hears) in new[] { ("montroche", true), ("eisenburg", true), ("lamarche", true),
            ("sandburg", false), ("tiel", false), ("tamast", false), ("kornfeld", false) })
        {
            var sim = new Simulation(b, city, 42);
            sim.Market.DeliverFood("lamarche", 349);
            Check(!sim.RumorPool().Any(r => r.Kind == "rally"), "below fraction");
            sim.HearRumors();
            sim.Market.DeliverFood("montroche", 1);
            var hints = sim.RumorPool().Where(r => r.Kind == "rally").ToArray();
            Check(hears ? hints is [{ Place: West, Subject: "", Deviation: 0 }] : hints.Length == 0,
                $"70 percent: own and immediate border inns only ({city})");
            if (!hears) continue;
            var before = sim.Cash;
            Check(sim.HearRumors().Rumors is [{ Kind: "rally" }] && sim.Cash == before - b.Rumors.Fee &&
                !sim.HearRumors().Rumors.Any(r => r.Kind == "rally"), "inserted topic once per inn day, one drink");
        }
        Console.WriteLine("PASS exact 70%, domestic and direct border only (even capital), dynamic paid topic once");
        var w = new Simulation(b, "eisenburg", 7);
        var m = w.Market;
        m.DeliverFood("tiel", 3700);
        m.DeliverFood("lamarche", 500);
        w.DrainEvents();
        foreach (var (day, stage) in new[] { (1, 0), (30, 0), (31, 1), (60, 1), (61, 2), (90, 2) })
        {
            while (w.Day < day) w.AdvanceDay();
            var items = w.RumorPool();
            Check(items.Where(r => r.Kind == "tension").ToArray() is [{ Place: West, Subject: Empire } r] &&
                r.Stage == stage && !items.Any(x => x.Kind == "rally" || x.Subject == "tension"),
                $"one paired story at stage {stage} day {day}");
            Check(w.HearRumors().Rumors is [{ Kind: "tension" } heard] && heard.Stage == stage, "one paid tension story");
            foreach (var realm in new[] { West, Empire })
                Check(m.ActiveEvents[(realm, "tension")] == new ActiveEvent(91 - day, 90) &&
                    m.History.Count(h => h == (1, realm, "tension")) == 1, "national event exactly in phase");
            Check(m.WarStateOf("eisenburg") == "tension" && m.WarStateOf("tiel") == "peace" &&
                !m.ActiveEvents.ContainsKey((South, "tension")), "nation-wide event but border-specific flow");
            Check(!w.DrainEvents().Any(e => e.Kind is "tension" or "rally"), "no company notices");
        }
        w.AdvanceDay();
        Check(m.PhaseBetween(West, Empire) == WarPhase.War && !m.ActiveEvents.Keys.Any(e => e.Event == "tension") &&
            !w.RumorPool().Any(r => r.Kind is "rally" or "tension"), "no tension once war begins");
        Console.WriteLine("PASS two national events, one named pair, three exact thirds of W1, no company notices");
    }
}
