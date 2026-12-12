using Muyeok.Core;
using System.Text.Json;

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

    public static void Merge(Balance daily, CargoMergeRules enabled)
    {
        var rules = daily with { CargoMerge = enabled, PriceModel = daily.PriceModel with { Noise = null, Events = null } };
        SaveData Snapshot(Simulation s) => JsonSerializer.Deserialize<SaveData>(s.Save())!;
        var empty = Snapshot(new Simulation(rules, "salzbrueck", 7));
        Simulation Loaded(params SaveLot[] cargo) => Simulation.Load(rules, JsonSerializer.Serialize(empty with {
            TimeDays = 10, Day = 10, Cargo = cargo.ToList() }));
        var first = new SaveLot("meat", "weidenfeld", 1, 100m, 2m);
        var last = first with { Day = 8, Cost = 102m, Tax = 4m };
        var grouped = Loaded(first, last);
        var merged = Snapshot(grouped).Cargo;
        Check(merged.Count == 1 && merged[0].Cost == 101m && merged[0].Tax == 3m && merged[0].Day == 1,
            "At exactly seven days and 2%, use average cost/tax and earliest expiry");
        Check(grouped.CargoCount == 2 && grouped.Quantity("meat") == 2 && grouped.FoodCarried == 2 &&
            grouped.CargoSummary()["meat"] == new CargoLine(2, 202m, 1), "Merged quantities are physical units");
        foreach (var other in new[] { last with { Cost = 102.01m }, last with { Day = 9 }, last with { Origin = "kornfeld" },
            last with { Good = "beer" }, last with { LossOk = true } })
            Check(Snapshot(Loaded(first, other)).Cargo.Count == 2, "Do not merge incompatible cargo");
        var chain = Loaded(first, last, last with { Cost = 103m });
        Check(Snapshot(chain).Cargo.Count == 2, "A moving average must not hide a price spread over 2%");
        var mixed = Loaded(first, last, first with { Origin = "kornfeld" }, first with { Origin = "kornfeld" });
        var partial = mixed.Quote("meat", false, 3, true);
        Check(partial.Units == 3 && partial.Cost == 302m && mixed.Trade("meat", false, 3, true) == partial &&
            mixed.Quantity("meat") == 1 && mixed.AverageCost("meat") == 100m, "Partial sale across two batches");
        var expired = Simulation.Load(rules, JsonSerializer.Serialize(Snapshot(grouped) with { Day = 31, TimeDays = 31 }));
        Check(expired.ExpiredCount("meat") == 2 && expired.FoodCarried == 0 &&
            expired.Quote("meat", false, 1, true).Failure == TradeFailure.Expired, "The entire batch expires together");
        var single = grouped.Quote("meat", false, 1, true);
        Check(single.Allowed && single.Cost == 101m && grouped.Trade("meat", false, 1, true) == single &&
            grouped.CargoCount == 1 && grouped.AverageCost("meat") == 101m, "A partial sale leaves the same unit cost");
        var raw = single.Total;
        var low = first with { Cost = raw * 0.999m, Tax = 0 };
        var high = low with { Cost = raw * 1.01m };
        Check(Loaded(low).Quote("meat", false, 1).Allowed &&
            Loaded(low, high).Quote("meat", false, 1).Failure == TradeFailure.Loss, "Judge loss at the combined average");
        var trader = new Simulation(rules, "kornfeld", 7);
        Check(trader.Trade("grain", true, 10).Units == 10 && Snapshot(trader).Cargo.Count < 10, "Compress actual purchases");
        var rival = trader.Rivals[0].Sim;
        rival.DebugCargo("meat", 6);
        Check(Snapshot(trader).Rivals![0].State.Cargo.Count == 1 && rival.CargoCount == 6, "Rival cargo uses the same batches");
        Check(Simulation.LootPicks(rival, trader, 0.5).SequenceEqual(new[] { 0, 0, 0 }), "Loot share uses units, not batches");
        var meals = rules with { Supply = rules.Supply with { PerPersonMonth = rules.Time.GameDaysPerMonth, PerHorseMonth = 0 } };
        var eater = new Simulation(meals, "kornfeld", 7);
        eater.DebugCargo("grain", 10);
        var eaten = eater.FoodPerMonth / rules.Time.GameDaysPerMonth;
        eater.AdvanceDay();
        Check(eaten > 0 && eaten < 10 && eater.CargoCount == 10 - eaten && eater.CargoBatches == 1,
            "A meal consumes only the owed units from a batch");
        var restored = Simulation.Load(rules, trader.Save());
        Check(restored.Save() == trader.Save() && restored.Rivals[0].Sim.CargoCount == 6, "Batch save round-trip");
        Check(Simulation.Load(daily, trader.Save()).Quantity("grain") == 10, "Disabling batching cannot lose inventory");
    }

    public static void Offline(Balance daily, TickSchedule offline)
    {
        var rules = daily with { Schedule = offline };
        var online = new Simulation(rules, "kornfeld", 2026);
        var original = new Simulation(daily, "kornfeld", 2026);
        for (var i = 0; i < 35; i++) { online.AdvanceDay(); original.AdvanceDay(); }
        Check(online.Save() == original.Save(), "Offline-only scheduling must not change normal time");
        var absent = new Simulation(rules, "kornfeld", 2026);
        var scheduled = new Simulation(daily with { Schedule = offline with { Enabled = true, OfflineBatch = false } }, "kornfeld", 2026);
        absent.CatchUp(63); scheduled.CatchUp(63);
        Check(absent.Save() == scheduled.Save(), "Offline market must use exactly the staggered schedule");
        Check(absent.Day == 63 && absent.Rivals[0].Sim.Day == 63, "Rivals must not skip days");
        var split = new Simulation(rules, "kornfeld", 2026);
        split.CatchUp(3); split.CatchUp(60);
        Check(split.Save() == absent.Save(), "Offline batches must survive a split absence");
        var clock = absent.Market.ExportStock()["T|day"];
        absent.AdvanceDay();
        Check(absent.Market.ExportStock()["T|day"] == clock, "The offline clock must stop on return");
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
        long carried = 0, batches = 0;
        double MeanPrice(Market market, string city) => daily.Goods.Keys.Where(g => market.HasListing(city, g)).Average(g => market.Price(city, g));
        string Band(Market market, string city) => market.Fulfillment(city) >= daily.Population.GrowAt ? "grow"
            : market.Fulfillment(city) < daily.Population.ShrinkBelow ? "shrink" : "hold";
        for (var day = 0; day < year; day++)
        {
            reference.CatchUp(1);
            candidate.CatchUp(1);
            carried += candidate.Rivals[0].Sim.CargoCount;
            batches += candidate.Rivals[0].Sim.CargoBatches;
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
        Console.WriteLine(FormattableString.Invariant($"MEASURE PERF {mode} rival days={year} worth={reference.Rivals[0].Worth:F2}:{candidate.Rivals[0].Worth:F2} cash={reference.Rivals[0].Sim.Cash:F2}:{candidate.Rivals[0].Sim.Cash:F2} unitDays={carried} batchDays={batches}"));
    }
}
