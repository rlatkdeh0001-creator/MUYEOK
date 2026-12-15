using Muyeok.Core;

internal static partial class TierTests
{
    public static void OpeningClocks(Balance live)
    {
        const string a = "lindenau", b = "nordheim";
        var km = Edge(new Simulation(live, a), a, b).Km;
        // A full crossing takes 1 day before construction and 1/2 day afterwards.
        // Both merchants depart before the first daily decision, half a day apart.
        var rules = Timed(live) with {
            RivalMeet = null, Rivals = [live.Rivals.Single() with { StartCity = a }],
            Travel = live.Travel with { BaseKmPerDay = 2 * km }
        };
        var failures = new List<string>();
        foreach (bool rivalFirst in new[] {false,true})
        {
            var world = new Simulation(rules,a);
            for (var i = 1; i < 30; i++) world.Market.Roads.Progress!.Cross(a,b,0);
            var rival = world.Rivals.Single().Sim;
            var lead = rivalFirst ? rival : world;
            var tail = rivalFirst ? world : rival;
            world.AdvanceTime(.125);
            Check(lead.BeginDirectTravel(b), "first departure");
            Near(lead.RemainingTravelDays,1,"duration at departure");
            world.AdvanceTime(.5);
            Check(tail.BeginDirectTravel(b), "second departure");
            var scenarios = new[] {world, RoundTrip(world)};
            foreach (var run in scenarios)
            {
                var slow = rivalFirst ? run : run.Rivals.Single().Sim;
                var fast = rivalFirst ? run.Rivals.Single().Sim : run;
                var changes = new List<RoadUpgrade>();
                run.Market.Roads.Upgraded += changes.Add;
                int steps = run == world ? 1 : 40;
                // t=1.125 opens. At 1.25 the follower has spent 0.5 days on an unbuilt
                // crossing and 0.125 on dirt, so 1/4 km remains and the ETA is 1/8 day.
                for (int i=0; i<steps; ++i) run.CatchUp(.625 / steps);
                Console.WriteLine($"R2 clock rivalFirst={rivalFirst} steps={steps} kmLeft={slow.RemainingKm:R} expected={km/4:R} eta={slow.RemainingTravelDays:R}");
                try
                {
                    Check(fast.CityId == b && fast.Destination == null && slow.Destination == b &&
                        Edge(run,a,b).Tier == "dirt" && changes.SequenceEqual([new RoadUpgrade(1,a,b,"dirt")]), "clock change count/timing");
                    Near(slow.RemainingKm, km/4, "follower distance");
                    Near(slow.RemainingTravelDays, .125, "follower ETA");
                    run.AdvanceTime(.125 - 1e-6);
                    Check(slow.Destination == b, "follower arrived early");
                    run.AdvanceTime(2e-6);
                    Check(slow.Destination == null && slow.CityId == b && changes.Count == 1, "follower late or duplicate opening");
                }
                catch (InvalidOperationException ex) { failures.Add($"rivalFirst={rivalFirst} steps={steps} {ex.Message}"); }
            }
        }
        Check(failures.Count == 0, string.Join("; ", failures));
        Console.WriteLine("PASS R2 shared opening clock: either leader, single or split, distance, ETA and arrival after load");
    }
}
