using Muyeok.Core;

internal static class ExpansionMeasure
{
    public static void Run(Balance live)
    {
        var market = new Market(live with { PriceModel = live.PriceModel with { Noise = null, Events = null },
            Population = live.Population with { Growth = null } });
        var year = live.Time.GameDaysPerMonth * 12;
        var totals = live.Cities.SelectMany(c => c.Value.Prod.Keys.Where(live.Processing.ContainsKey).Select(g => (City: c.Key, Good: g)))
            .ToDictionary(key => key, _ => (Made: 0.0, Short: 0));
        for (var day = 0; day < year; day++)
        {
            market.AdvanceDay();
            foreach (var key in totals.Keys)
            {
                var units = market.LastProduction(key.City, key.Good);
                var full = market.DailyProduction(key.City, key.Good);
                var t = totals[key];
                totals[key] = (t.Made + units, t.Short + (units + 1e-9 < full ? 1 : 0));
            }
        }
        foreach (var (key, t) in totals)
            Console.WriteLine(FormattableString.Invariant($"MEASURE EXP1 workshop {key.City} {key.Good} {year}d produced={t.Made:F2} shortageDays={t.Short}"));

        foreach (var (good, destination, route) in new (string, string, string[])[] {
            ("meat", "kornfeld", ["weidenfeld", "kornfeld"]),
            ("wool", "tiel", ["schneefeld", "tiel", "weidenfeld", "tiel"]),
            ("wood", "tiel", ["holzhafen", "tiel"]) })
        {
            var sim = AutoRouteTest.Party(live, 20, origin: route[0]);
            var delivered = 0;
            sim.CashBook = (kind, city, item, units, _) => { if (kind == "sell" && city == destination && item == good) delivered += units; };
            var stops = route.Select(city => new AutoStop(city, city == destination ? new() : new() { [good] = "high" }, new())).ToArray();
            if (!sim.ConfigureAutoTrade("auto", stops) || !sim.StartAutoTrade()) throw new Exception($"Could not start {good} measurement");
            sim.CatchUp(90);
            Console.WriteLine(FormattableString.Invariant($"MEASURE EXP1 route {good} {string.Join('-', route)} 90d cash={sim.Cash:F2} delivered={delivered} laps={sim.AutoLaps}"));
        }
        var world = new Simulation(live with { Player = live.Player with { StartingCash = 1_000_000m } }, "kornfeld", 2026);
        foreach (var rival in world.Rivals)
            Console.WriteLine(FormattableString.Invariant($"MEASURE EXP1 rival {rival.Data.Id} 0d cash={rival.Sim.Cash:F2} worth={rival.Worth:F2} animals={rival.Sim.Animals} wagons={rival.Sim.Wagons}"));
        world.CatchUp(year);
        foreach (var rival in world.Rivals)
            Console.WriteLine(FormattableString.Invariant($"MEASURE EXP1 rival {rival.Data.Id} {year}d cash={rival.Sim.Cash:F2} worth={rival.Worth:F2} animals={rival.Sim.Animals} wagons={rival.Sim.Wagons}"));
    }
}
