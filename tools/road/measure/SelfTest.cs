using Muyeok.Core;

internal static partial class Exp2Measure
{
    static void TestRoad(Balance data)
    {
        // Guaranteed branches in a disposable rules copy. Never timed or used as measurement data.
        var direct = Drive(data, "tiel", "westheim", true);
        Check(direct.Path.Length == 2 && direct.Days > 0, "direct travel");
        var path = Drive(data, "tiel", "tamast", false);
        Check(path.Path.Length > 2 && path.Days > 0, "waypoint travel");
        foreach (var kind in new[] { "small", "large" })
        {
            var encounters = data.Encounters with {
                ChancePerDay = new() { ["high"] = 1 },
                TierWeights = new() { ["high"] = new() { [kind] = 1 } }
            };
            var rules = data with { Encounters = encounters, PriceModel = data.PriceModel with { Events = null } };
            var day = West(rules, 1);
            var e = day.Events.Single();
            Check(e.Day == 1 && e.Tier == direct.Tiers.Single() && e.Monster == encounters.Tiers[kind].Name,
                "daily roll must use active road");
            Check(kind == "small" ? e.Avoided && e.Outcome == "monster_avoided" : !e.Avoided && e.Outcome == "fled",
                "avoided and caught are mutually exclusive; fleeing follows a catch");
        }
        var quiet = data with { Encounters = data.Encounters with { ChancePerDay = new() } };
        var trip = West(quiet, 45);
        Check(trip.Laps > 0 && trip.Events.Length == 0 && trip.Days == 45, "wrong lap or phantom encounter");
        using var sink = new StringWriter();
        var stdout = Console.Out;
        try { Console.SetOut(sink); Check(Offline19(data, false) == 0, "#19 conditions"); }
        finally { Console.SetOut(stdout); }
        Check(sink.ToString().Contains("\"days\":21600") && !sink.ToString().Contains("seconds"), "unexpected timing");
        Console.WriteLine("PASS travel / auto / encounter / avoidance / #19 config (untimed)");
    }
}
