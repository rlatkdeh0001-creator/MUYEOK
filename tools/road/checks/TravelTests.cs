using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    // Same active-leg checks as EXP2, now requiring the exact R1 tier (including west gravel).
    public static void Direct(Balance live)
    {
        var quiet = Quiet(live);
        foreach (var edge in live.TravelRoutes)
        foreach (var road in new[] { edge, edge.Reverse() })
        {
            var sim = new Simulation(quiet, road.A, 44);
            var rate = Speeds[Array.IndexOf(Tiers, road.Tier)];
            var key = $"{road.A}->{road.B} {road.Tier}";
            Check(sim.BeginDirectTravel(road.B) && sim.TravelRate == rate && sim.RemainingKm == road.Km &&
                  sim.ActiveJourney!.Legs.Single().Road == road, $"{key} direct rate or distance");
            Near(sim.EstimateDays(road), road.Km / (Base * rate), $"{key} direct days");
            sim.AdvanceTime(.25);
            var state = JsonNode.Parse(sim.Save())!;
            var leg = state["Legs"]![0]!;
            Check((string)leg["Tier"]! == road.Tier, $"{key} missing active tier");
            var copy = RoundTrip(sim);
            Check(copy.TravelRate == rate, $"{key} active rate changed on load");
            sim.CatchUp(.25);
            copy.CatchUp(.25);
            Check(sim.Save() == copy.Save(), $"{key} offline replay");
            Near(copy.LegKmElapsed, 12.5 * rate, $"{key} progress");
            leg["Tier"] = road.Offroad ? "dirt" : "none";
            Reject(() => Simulation.Load(quiet, state.ToJsonString()), $"{key} stale leg");
            leg["Tier"] = road.Tier;
            leg["A"] = "unknown";
            Reject(() => Simulation.Load(quiet, state.ToJsonString()), $"{key} unknown origin");
        }
        Console.WriteLine("PASS R1 direct: all links both ways, rates, saved legs, offline progress and mismatch rejection");
    }

    public static void Times(Balance live)
    {
        const string a = "tiel", b = "nordheim";
        const double km = 187.5, epsilon = 1.0 / 1024;
        var rules = Timed(live);
        for (int i = 0; i < Tiers.Length; ++i)
        {
            var sim = new Simulation(rules, a);
            if (i == 0) Step(sim, b, a, -1);
            for (int n = 1; n < i; n++) Step(sim, b, a, 1);
            var rate = Speeds[i];
            var days = km / (Base * rate);
            var road = sim.DirectRoutes().Single(r => r.B == b);
            Check(road.Tier == Tiers[i] && road.Km == km, $"{Tiers[i]} direct snapshot");
            Near(sim.EstimateDays(road), days, "edge ETA");
            Near(sim.EstimateDays(sim.FindRoute(b)!), days, "journey ETA");
            sim.AdvanceTime(.125);
            Check(sim.BeginDirectTravel(b) && sim.TravelDaysLeft == Math.Ceiling(days), $"{Tiers[i]} departure");
            Near(sim.EstimateDays(sim.ActiveJourney!), days, "plan ETA");
            Near(sim.EstimateDays(sim.ActiveJourney!.Legs.Single()), days, "leg ETA");
            Near(sim.TravelRate, rate, "moving rate");
            sim.AdvanceTime(.25);
            Near(sim.LegKmElapsed, Base * rate * .25, "online km");
            Check(sim.SetManual(true), "manual start");
            Near(sim.TravelRate, rate * 2, "manual multiplier");
            sim.AdvanceTime(.125);
            Near(sim.LegKmElapsed, Base * rate * .5, "manual km");
            sim.CatchUp(.25);
            Check(!sim.Manual, "manual left enabled offline");
            Near(sim.LegKmElapsed, Base * rate * .75, "offline km");
            Near(sim.RemainingTravelDays, days - .75, "days remaining after mixed driving");
            var copy = RoundTrip(sim);
            copy.CatchUp(days - .75 - epsilon);
            Check(copy.Destination == b && copy.TravelDaysLeft == 1, $"{Tiers[i]} early arrival");
            Near(copy.RemainingKm, Base * rate * epsilon, "just before arrival");
            copy.AdvanceTime(epsilon);
            Check(copy.CityId == b && copy.Destination == null && copy.TravelDaysLeft == 0, $"{Tiers[i]} late arrival");
        }
        // Real terrain plus wagon and an over-limit herd; no starvation in these timing fixtures.
        var party = new StartParty(Enumerable.Repeat("camel", 110).ToArray(), 1);
        var heavy = rules with { Player = rules.Player with { StartParty = party } };
        foreach (var (from, to, terrain) in new[] { ("eisenburg", "bergstadt", .7), ("tamast", "kornfeld", 1.5) })
        {
            var sim = new Simulation(heavy, from);
            Check(sim.BeginDirectTravel(to), $"heavy departure {from}");
            Step(sim, to, from, -1);
            for (int i = 0; i < Tiers.Length; i++)
            {
                if (i > 0) Step(sim, from, to, 1);
                var rate = .9 * .9 * terrain * Speeds[i]; // 1 wagon, 10 extra animals
                Near(sim.TravelRate, rate, $"{from}/{Tiers[i]} stacked rate");
                Near(sim.RemainingTravelDays, sim.RemainingKm / (Base * rate), "stacked ETA");
                var at = sim.LegKmElapsed;
                sim.AdvanceTime(.125);
                Near(sim.LegKmElapsed - at, Base * rate * .125, "stacked km");
            }
        }
        var weather = new Simulation(rules with { PriceModel = live.PriceModel }, "torburg");
        weather.Market.StartEvent("aquitania", "harsh_winter", 30);
        Check(weather.BeginDirectTravel("lamarche"), "winter gravel departure");
        Near(weather.TravelRate, .7 * 1.25, "winter on one endpoint");
        Step(weather, "lamarche", "torburg", 1);
        Near(weather.TravelRate, .7 * 1.5, "winter after promotion");
        Console.WriteLine("PASS R1 times: five ETAs and arrival boundaries, manual/offline, terrain, weather, wagon and herd");
    }

    public static void InFlight(Balance live)
    {
        const string a = "tiel", b = "nordheim", c = "kaltenbrunn";
        const double km = 187.5;
        var sim = new Simulation(Timed(live), a);
        Check(sim.BeginTravel(c) && sim.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([b, c]), "two-leg fixture");
        sim.AdvanceTime(1.5);
        var here = sim.Spot;
        var left = sim.RemainingKm;
        Step(sim, c, b, -1);
        Step(sim, b, a, 1);
        Check(sim.Spot == here && sim.RemainingKm == left && sim.LegIndex == 0 && sim.TravelRate == 1.25 &&
              sim.ActiveJourney!.Legs.Select(l => l.Road.Tier).SequenceEqual(["gravel", "none"]), "current or future leg stale");
        var first = (km - 1.5 * Base) / (Base * 1.25);
        var total = first + km / (Base * .5);
        Near(sim.RemainingTravelDays, total, "immediate mixed ETA");
        Check(sim.TravelDaysLeft == Math.Ceiling(total), "rounded ETA was not refreshed");
        var copy = RoundTrip(sim);
        foreach (var run in new[] { sim, copy })
        {
            run.AdvanceTime(first + .25);
            Check(run.LegIndex == 1 && run.LastSeen[b].Day == Math.Floor(1.5 + first) && run.TravelRate == .5, "changed waypoint rate or quote date");
            Near(run.LegKmElapsed, Base * .5 * .25, "new leg km");
            Step(run, a, b, 1); // already traversed; its saved tier must not become stale either
            Step(run, b, c, 1);
            Near(run.TravelRate, 1, "current crossing promotion");
            Check(RoundTrip(run).ActiveJourney!.Legs[0].Road.Tier == "paved", "stale completed leg in save");
            var before = run.Spot!.Value;
            var saved = run.Save();
            var preview = run.PreviewReroute(b)!;
            Check(preview.Legs.Single().B == b && run.Save() == saved, "reroute preview mutated the plan");
            Near(run.EstimateDays(preview), before.Km / Base, "reverse preview duration");
            Check(run.ChangeDestination(b), "reverse mid-leg");
            Near(run.Spot!.Value.Along, before.Along, "reverse teleported");
            var offset = run.ActiveJourney!.Legs.Single().StartOffset;
            Step(run, b, c, 1);
            Check(run.ActiveJourney!.Legs.Single().StartOffset == offset && run.TravelRate == 1.25, "offset reset by edit");
            Near(run.RemainingKm, before.Km, "return distance");
            Near(RoundTrip(run).RemainingTravelDays, before.Km / (Base * 1.25), "restored partial leg");
        }
        Check(sim.Save() == copy.Save(), "deterministic edited continuation");
        Console.WriteLine("PASS R1 in transit: current/future tiers, immediate ETA, waypoint memory, reverse offset and replay");
    }
}
