using Muyeok.Core;

internal static partial class TierTests
{
    public static void LegacyTurns(Balance live, Balance r1)
    {
        const string a = "lindenau", b = "nordheim", c = "kaltenbrunn";
        var oldRules = Timed(r1);
        var rules = Timed(live);
        Simulation Migrate(Simulation old)
        {
            var text = old.Save();
            Check(old.Spot != null && old.ActiveJourney!.Legs[old.LegIndex].StartOffset > 0 &&
                !text.Contains("Returning") && !text.Contains("RoadProgress"), "R1 partial leg fixture");
            var restored = Simulation.Load(rules,text);
            Check(restored.Spot == old.Spot && restored.Destination == old.Destination, "migration moved a caravan");
            return RoundTrip(restored);
        }
        void Finish(Simulation run, string dest, int expected)
        {
            run.AdvanceTime(run.RemainingTravelDays + 1e-6);
            Check(run.Destination == null && run.CityId == dest, "legacy trip did not finish");
            Check(run.Market.Roads.Progress!.Passages(a,b) == expected, $"R1 partial to {dest} expected {expected} crossings, got {run.Market.Roads.Progress.Passages(a,b)}");
        }
        var old = new Simulation(oldRules, a);
        Check(old.BeginDirectTravel(b), "legacy departure");
        old.AdvanceTime(old.RemainingTravelDays / 2);
        Check(old.ChangeDestination(a), "legacy reversal");
        old.AdvanceTime(.125);
        Finish(Migrate(old), a, 0);
        var reverseAgain = Migrate(old);
        Check(reverseAgain.ChangeDestination(b), "legacy second reversal");
        Finish(reverseAgain, b, 1);
        Check(old.ChangeDestination(b), "R1 resume towards original destination");
        Finish(Migrate(old), b, 1);
        var via = new Simulation(oldRules, c);
        Check(via.BeginTravel(a) && via.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([b,a]), "legacy waypoint");
        via.AdvanceTime(via.EstimateDays(via.ActiveJourney!.Legs[0]) + .25);
        Check(via.LegIndex == 1 && via.ChangeDestination(b), "legacy reversal after waypoint");
        Finish(Migrate(via), b, 0);
        Check(via.CityId == c && via.LastSeen.ContainsKey(b) && !via.LastSeen.ContainsKey(a),
            "R1 only the intermediate endpoint is known");
        var resumed = Migrate(via);
        Check(resumed.ChangeDestination(a), "return to the original destination after loading");
        var continued = RoundTrip(resumed);
        Console.WriteLine($"R2 resumed via: departure={continued.CityId} memory={string.Join(',',continued.LastSeen.Keys)} to={continued.Destination} leg={continued.ActiveJourney!.Legs[0]}");
        Finish(continued, a, 1);
        Console.WriteLine("PASS R2 one known endpoint: return to waypoint excluded, resumed full passage after migration credited");
        Console.WriteLine("PASS R2 R1 v4 partial legs: no return credit, second reversal and forward counted, waypoint return excluded");
        var errors = new List<string>();
        void NoPhantom(Simulation test, string mode)
        {
            test = RoundTrip(test);
            test.AdvanceTime(test.RemainingTravelDays + 1e-6);
            var progress = test.Market.Roads.Progress!;
            var counted = progress.Passages(a,b);
            Console.WriteLine($"R2 partial {mode}: reached {test.CityId} crossings={counted}");
            Check(test.Destination == null && test.CityId == b,"unknown leg did not reach waypoint");
            if (counted != 0) errors.Add(mode);
            Check(test.BeginDirectTravel(a), "next normal crossing");
            test.AdvanceTime(test.RemainingTravelDays + 1e-6);
            Check(test.CityId == a && progress.Passages(a,b)==counted+1, "lost next full crossing");
        }
        Check(via.ChangeDestination(a), "old via re-reversal");
        var unknown = Migrate(via);
        Check(unknown.ChangeDestination(b), "revert after migration");
        NoPhantom(unknown,"waypoint re-turn");
        var loop = new Simulation(oldRules,a);
        Check(loop.BeginTravel(c) && loop.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([b,c]), "old looping journey");
        loop.AdvanceTime(loop.EstimateDays(loop.ActiveJourney!.Legs[0]) + .25);
        Check(loop.LegIndex == 1 && loop.ChangeDestination(a), "back towards departure via waypoint");
        loop.AdvanceTime(.5);
        Check(loop.LegIndex == 1 && loop.ChangeDestination(b) && loop.CityId == a &&
            loop.ActiveJourney!.Legs[0].A == a, "turn before reaching original departure");
        NoPhantom(Migrate(loop), "stale CityId");
        var ambiguous = Migrate(loop);
        Check(ambiguous.LastSeen.ContainsKey(a) && ambiguous.LastSeen.ContainsKey(b) &&
            ambiguous.ChangeDestination(a), "two known endpoints: first reversal");
        ambiguous = RoundTrip(ambiguous);
        Check(ambiguous.ChangeDestination(b), "two known endpoints: second reversal");
        NoPhantom(ambiguous, "both endpoints remembered; two more turns");
        Check(errors.Count == 0, "R2 credited incomplete legacy legs: " + string.Join(", ",errors));
        Console.WriteLine("PASS R2 unknown old direction: repeated reversals and stale departure do not grant a crossing; next complete leg credited");
    }
}
