using Muyeok.Core;

internal static class AutoRouteFixMeasure
{
    public static void Run(Balance rules)
    {
        var routes = new (string Name, string[] Stops)[]
        {
            ("K-T-S", ["kornfeld", "tiel", "salzbrueck"]),
            ("K-T", ["kornfeld", "tiel"]),
            ("K-S", ["kornfeld", "salzbrueck"]),
            ("T-S", ["tiel", "salzbrueck"]),
            ("T-E", ["tiel", "eisenburg"]),
            ("E-T-K", ["eisenburg", "tiel", "kornfeld"]),
            ("T-Ta", ["tiel", "tamast"]),
        };
        var runs = new (bool Calm, ulong Seed)[] { (true, 2529), (false, 2529), (false, 7), (false, 99) };
        foreach (var (name, stops) in routes)
        foreach (var mode in new[] { "auto", "profit" })
        {
            var samples = runs.Select(run =>
            {
                var sim = AutoRouteTest.Party(rules, 20, calm: run.Calm, origin: stops[0], seed: run.Seed);
                if (!sim.ConfigureAutoTrade(mode, stops.Select(city => new AutoStop(city, new(), new())).ToList()) || !sim.StartAutoTrade())
                    throw new Exception($"Measurement route {name} ({mode}) could not start");
                sim.CatchUp(30 - sim.Day); // Same 30 + 60 day advance as profit_probe/Probe.cs.
                sim.CatchUp(90 - sim.Day);
                return (run.Calm, run.Seed, sim.Cash, Fulfillment: stops.Average(sim.Market.Fulfillment));
            }).ToArray();
            foreach (var sample in samples)
                Console.WriteLine(FormattableString.Invariant($"MEASURE P2d-3 {name} {mode} 90d {(sample.Calm ? "calm" : "events")} seed={sample.Seed} cash={sample.Cash:F2} fulfillment={sample.Fulfillment:F8}"));
            var events = samples.Where(s => !s.Calm);
            Console.WriteLine(FormattableString.Invariant($"MEASURE P2d-3 {name} {mode} 90d events mean cash={events.Average(s => s.Cash):F2} fulfillment={events.Average(s => s.Fulfillment):F8}"));
        }
    }
}
