using Muyeok.Core;

static partial class WarChecks
{
    static void Precision(Balance live)
    {
        var b = Fixed(live) with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 90 } };
        static void EqualCities(Market m, int population)
        {
            foreach (var city in new[] { "lamarche", "montroche", "beaumarche", "tamast" })
                m.SetPopulation(city, population);
        }
        var tied = new Market(b, 7);
        EqualCities(tied, 101);
        tied.DeliverFood("tiel", 1_000_000);
        tied.DeliverFood("lamarche", 60_000);
        tied.DeliverFood("tamast", 20_000);
        tied.AdvanceDay();
        bool ordinal = tied.ExportWars() is [{ A: West, B: Empire, Phase: WarPhase.Tension }];

        var large = new Market(b, 7);
        EqualCities(large, 100);
        // One genuine unit above the proportional tie must not be rounded away.
        const long n = 1L << 55;
        large.RestoreRealmFood([new(Empire, 1L << 61), new(West, 3 * n), new(South, n + 1)]);
        large.AdvanceDay();
        bool higher = large.ExportWars() is [{ A: South, B: Empire, Phase: WarPhase.Tension }];

        var exact = new Market(b with { WarCycle = b.WarCycle! with { GaugeThresholdDays = 1.1 } }, 7);
        exact.DeliverFood("tiel", 4069);
        exact.DeliverFood("tamast", 153);
        Check(!exact.RallyRumor(South), "one below 70% of 220");
        exact.DeliverFood("tamast", 1);
        Check(exact.RallyRumor(South), "exactly 70% of 220");
        exact.DeliverFood("tamast", 66);
        exact.AdvanceDay();
        Check(exact.ExportWars() == null, "one below 4070 must not start");
        exact.DeliverFood("tiel", 1);
        exact.AdvanceDay();
        bool full = exact.ExportWars() is [{ A: South, B: Empire, Phase: WarPhase.Tension }];
        Check(ordinal && higher && full,
            $"proportional ordinal={ordinal}; large +1={higher}; T=1.1 exact={full}; thresholds {exact.RealmThreshold(Empire):R}/{exact.RealmThreshold(South):R}");
        Console.WriteLine("PASS proportional ordinal tie, large one-unit lead, decimal T and 70% exact vs one short");
    }
}
