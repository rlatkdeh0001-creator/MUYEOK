using Muyeok.Core;

static partial class WarChecks
{
    static void Exact(Balance live)
    {
        var rules = live with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 90 } };
        Market Mixed()
        {
            var m = new Market(rules, 7);
            m.SetPopulation("lamarche", 125);
            m.SetPopulation("montroche", 1250);
            m.SetPopulation("beaumarche", 640);
            return m;
        }
        var test = Mixed();
        test.DeliverFood("lamarche", 31499);
        Check(!test.RallyRumor(West), "below exact mixed rumor");
        test.DeliverFood("lamarche", 1);
        Check(test.RallyRumor(West), "exact mixed rumor");
        test.DeliverFood("lamarche", 13499);
        test.AdvanceDay();
        Check(test.ExportWars() == null, "mixed threshold short");
        test.DeliverFood("lamarche", 1);
        test.AdvanceDay();
        Check(test.ExportWars() is [{ Opening: { Attacker: West, AttackerFill: 1, Defender: Empire } }], "mixed threshold");
        const decimal unit = 0.000000001m;
        foreach (var (west, south, defender) in new[] {
            (50000m, 20000m, West), (50000m + unit, 20000m, South), (50000m, 20000m + unit, West) })
        {
            var m = Mixed();
            m.RestoreRealmFood([new(Empire, 1_000_000), new(West, west), new(South, south)]);
            m.AdvanceDay();
            Check(m.ExportWars() is [{ Opening: { Attacker: Empire } note }] && note.Defender == defender, "mixed fractional lead");
        }
        const long big = 1L << 55;
        foreach (var delta in new[] { 0m, unit, 1m })
        {
            var m = new Market(rules);
            foreach (var city in new[] { "lamarche", "montroche", "beaumarche", "tamast" }) m.SetPopulation(city, 100);
            m.RestoreRealmFood([new(Empire, 1L << 61), new(West, 3 * big + delta), new(South, big)]);
            m.AdvanceDay();
            Check(m.ExportWars() is [{ Opening: { Attacker: Empire } note }] && note.Defender == (delta == 0 ? West : South),
                "large fractional lead");
        }
        var exact = new Market(live with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 1.1 } });
        exact.DeliverFood("tamast", 153);
        Check(!exact.RallyRumor(South), "below 70%");
        exact.DeliverFood("tamast", 1);
        Check(exact.RallyRumor(South), "70%");
        exact.DeliverFood("tamast", 65);
        exact.AdvanceDay();
        Check(exact.ExportWars() == null, "below 100%");
        exact.DeliverFood("tamast", 1);
        exact.AdvanceDay();
        Check(exact.ExportWars() is [{ Opening: { Attacker: South, AttackerFill: 1 } }], "T=1.1 exact");
        Console.WriteLine("PASS exact mixed population, 70/100%, T=1.1, proportional tie and 1e-9 beyond 2^53");
    }
}
