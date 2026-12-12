using Muyeok.Core;

internal static class PerformanceTest
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Schedule(Balance daily, TickSchedule draft)
    {
        var quiet = daily with { PriceModel = daily.PriceModel with { Events = null, Noise = null },
            Population = daily.Population with { Growth = null }, Rivals = [] };
        foreach (var interval in new[] { 0, 1 })
        {
            var same = quiet with { Schedule = new(true, interval, interval) };
            var a = new Simulation(quiet, "kornfeld", 7);
            var b = new Simulation(same, "kornfeld", 7);
            a.CatchUp(63); b.CatchUp(63);
            Check(a.Save() == b.Save(), $"Period {interval} must be identical to daily");
        }

        // Give every probe town a sell-only pile (a capital can otherwise list every good).
        var scheduled = quiet with { Schedule = draft, Cities = quiet.Cities.ToDictionary(
            c => c.Key, c => c.Value with { Pop = 1_000 }) };
        var market = new Market(scheduled);
        var cities = quiet.Cities.Keys.Order(StringComparer.Ordinal).ToArray();
        var first = cities[0]; // phase 0: due on the last day of a period
        var stock = market.ExportStock();
        var side = stock.Keys.First(k => k.StartsWith($"S|{first}|", StringComparison.Ordinal));
        var shortage = stock.Keys.First(k => k.StartsWith($"N|{first}|", StringComparison.Ordinal));
        stock[side] += 100;
        stock[shortage] = 1;
        market.ImportStock(stock);
        var initial = market.Fulfillment(first);
        var checkpoint = new Market(scheduled);
        var responses = new HashSet<int>();
        var probe = cities.Select(c => stock.Keys.First(k => k.StartsWith($"S|{c}|", StringComparison.Ordinal))).ToArray();
        foreach (var k in probe) stock[k] += 10;
        market.ImportStock(stock);
        var waiting = probe.ToHashSet();
        for (var day = 1; day <= draft.FulfillmentDays; day++)
        {
            market.AdvanceDay();
            var current = market.ExportStock();
            if (waiting.RemoveWhere(k => current[k] != stock[k]) > 0) responses.Add(day);
            if (day < draft.NpcDays) Check(current[side] == stock[side], "NPC flow before its city phase");
            if (day == draft.NpcDays)
            {
                var expected = stock[side] - 110 * market.FlowRate(first) * draft.NpcDays;
                Check(Math.Abs(current[side] - expected) < 1e-9, "First city must receive one full NPC period");
            }
            if (day < draft.FulfillmentDays) Check(market.Fulfillment(first) == initial, "Fulfillment updated too soon");
            if (day == 3)
            {
                checkpoint.ImportStock(current);
                checkpoint.ImportFulfillment(market.ExportFulfillment());
            }
            if (day > 3)
            {
                checkpoint.AdvanceDay();
                Check(checkpoint.ExportStock().SequenceEqual(current) &&
                    checkpoint.ExportFulfillment().SequenceEqual(market.ExportFulfillment()), "Lost city phases on reload");
            }
        }
        Check(waiting.Count == 0 && responses.Count == draft.NpcDays, "Spread deliveries over the week");
        Check(market.Fulfillment(first) != initial, "First city did not check fulfillment on its monthly boundary");
        var growing = new Market(scheduled with { Population = daily.Population });
        var growthDays = 0;
        for (var day = 0; day < draft.FulfillmentDays; day++)
        {
            var count = growing.GrowthLog.Count;
            growing.AdvanceDay();
            if (growing.GrowthLog.Count != count) growthDays++;
        }
        Check(growthDays > 1, "Population changes must be staggered, not all processed together");
        Check(growing.GrowthLog.Select(x => x.City).Distinct().Count() == growing.GrowthLog.Count &&
            growing.GrowthLog.Count > 1, "At most one monthly growth check per city");
        Console.WriteLine("PASS 39 Schedule: 0/1 daily parity, staggered weekly flow, monthly fulfillment, growth and midweek reload.");
    }

    // Read-only 360-day observations: no tolerances or pass/fail conditions on economic differences.
    public static void CompareYear(string mode, Balance daily, Balance experiment)
    {
        static Simulation World(Balance rules) => new(rules with { Player = rules.Player with { StartingCash = 1_000_000m } }, "kornfeld", 2026);
        var reference = World(daily);
        var candidate = World(experiment);
        var cities = daily.Cities.Keys.ToArray();
        var year = daily.Time.GameDaysPerMonth * 12;
        var before = new double[cities.Length];
        var after = new double[cities.Length];
        double MeanPrice(Market market, string city) => daily.Goods.Keys.Where(g => market.HasListing(city, g)).Average(g => market.Price(city, g));
        string Band(Market market, string city) => market.Fulfillment(city) >= daily.Population.GrowAt ? "grow"
            : market.Fulfillment(city) < daily.Population.ShrinkBelow ? "shrink" : "hold";
        for (var day = 0; day < year; day++)
        {
            reference.CatchUp(1);
            candidate.CatchUp(1);
            for (var i = 0; i < cities.Length; i++)
            {
                before[i] += MeanPrice(reference.Market, cities[i]);
                after[i] += MeanPrice(candidate.Market, cities[i]);
            }
        }
        for (var i = 0; i < cities.Length; i++)
        {
            var c = cities[i];
            var a = reference.Market; var b = candidate.Market;
            var changesA = a.GrowthLog.Count(x => x.City == c);
            var changesB = b.GrowthLog.Count(x => x.City == c);
            Console.WriteLine(FormattableString.Invariant($"MEASURE PERF {mode} {c} days={year} pop={a.Population(c)}:{b.Population(c)} price={before[i]/year:F6}:{after[i]/year:F6} pct={100*(after[i]/before[i]-1):R} fulfillment={a.Fulfillment(c):F8}:{b.Fulfillment(c):F8} band={Band(a,c)}:{Band(b,c)} changes={changesA}:{changesB}"));
        }
        Console.WriteLine(FormattableString.Invariant($"MEASURE PERF {mode} rival days={year} worth={reference.Rivals[0].Worth:F2}:{candidate.Rivals[0].Worth:F2} cash={reference.Rivals[0].Sim.Cash:F2}:{candidate.Rivals[0].Sim.Cash:F2}"));
    }
}
