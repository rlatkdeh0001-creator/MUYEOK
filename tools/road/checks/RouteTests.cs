using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    const string Port = "salzbrueck", Via = "suedufer", Town = "sandburg";
    static readonly double CrossingKm = double.Hypot(356.25 - 330, 150 - 337.5) * 1.2;

    static void Path(Simulation sim, bool detour, string tier, double days)
    {
        foreach (var (a, b) in new[] { (Port, Town), (Town, Port) })
        {
            string[] stops = detour ? [Via, b] : [b];
            var journey = sim.RouteBetween(a, b)!;
            Check(journey.Legs.Select(r => r.B).SequenceEqual(stops) && journey.Legs.All(r => r.Tier == tier),
                $"{a}/{b}: stale path or tier; expected {string.Join('/', stops)} {tier}");
            Near(journey.TotalKm, detour ? 281.25 : CrossingKm, "time choice must not rescale km");
            Near(sim.EstimateDays(journey), days, "time-optimal ETA");
            if (a == sim.CityId) Check(sim.FindRoute(b)!.Legs.SequenceEqual(journey.Legs), "FindRoute disagrees with RouteBetween");
        }
    }

    public static void Routing(Balance live)
    {
        var rules = Timed(live);
        var sim = new Simulation(rules, Port);
        var other = new Simulation(rules, Port);
        var before = other.Save();
        Check(sim.Save() == before, "different starting state");
        Path(sim, true, "dirt", 281.25 / Base);
        Path(other, true, "dirt", 281.25 / Base);
        Check(sim.Trade("salt", true, 1).Units == 1, "load salt");
        var buy = sim.Market.BuyPrice(Port, "salt");
        var sell = sim.Market.SellPrice(Town, "salt");
        Step(sim, Town, Port, 1);
        Path(sim, false, "dirt", CrossingKm / Base);
        Step(sim, Port, Via, 1);
        Step(sim, Town, Via, 1);
        // 281.25 / 1.25 = 225 effective km, narrowly faster than the 227.19 km dirt shortcut.
        Path(sim, true, "gravel", 281.25 / (1.25 * Base));
        Step(sim, Port, Town, 1);
        Path(sim, false, "gravel", CrossingKm / (Base * 1.25));
        Step(sim, Town, Port, -1);
        Path(sim, true, "gravel", 9);
        Check(sim.Market.BuyPrice(Port, "salt") == buy && sim.Market.SellPrice(Town, "salt") == sell,
            "editing a grade changed spot prices");
        Check(sim.BeginTravel(Town) && sim.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([Via, Town]), "player detour");
        sim.CatchUp(9);
        Check(sim.CityId == Town && sim.Destination == null && sim.LastSeen[Via].Day == 4, "detour arrival or price memory");
        Check(sim.Trade("salt", false, 1, allowLoss: true).Units == 1, "sell salt after grade change");
        var merit = 18 * CrossingKm / 125;
        Near(sim.SkillXp["조미료"], merit, "post-edit merit is shortest physical km");
        Near(sim.Invest[Port], merit * .3, "origin investment");
        Near(sim.Invest[Town], merit * .7, "destination investment");
        Path(other, true, "dirt", 281.25 / Base);
        Check(other.Save() == before && new Simulation(rules, Port).Save() == before, "state leaked to another simulation");
        Console.WriteLine("PASS R1 routing: shortcut vs faster detour, bidirectional cache, price, physical merit and isolation");
    }

    public static void Auto(Balance live)
    {
        var rules = Timed(live) with { AutoTrade = live.AutoTrade! with { UnlockPower = 0 } };
        foreach (var mode in new[] { "auto", "profit" })
        {
            var run = new Simulation(rules, Port);
            Path(run, true, "dirt", 281.25 / Base);
            Step(run, Port, Town, 1);
            Step(run, Town, Port, 1);
            Check(run.ConfigureAutoTrade(mode, [new(Port, new(), new()), new(Town, new(), new())]) && run.StartAutoTrade() &&
                run.ActiveJourney!.Legs.Single().Road.Tier == "gravel", $"{mode}: selected stale path");
            Near(run.RemainingTravelDays, CrossingKm / (Base * 1.25), $"{mode}: dispatch ETA");
        }
        var sim = new Simulation(rules, Port);
        // Manual *orders* with automatic driving: no speculative purchases can mask the route under test.
        Check(sim.ConfigureAutoTrade("manual", [new(Port, new(), new()), new(Town, new(), new())]) && sim.StartAutoTrade(), "start auto route");
        Check(sim.AutoTradeRunning && sim.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([Via, Town]), "auto took slow shortcut");
        sim.AdvanceTime(.5);
        Step(sim, Town, Port, 1);
        Step(sim, Town, Port, 1);
        var copy = RoundTrip(sim);
        foreach (var run in new[] { sim, copy })
        {
            run.CatchUp(281.25 / Base - .5);
            Check(run.CityId == Town && run.AutoTradeRunning && run.Destination == Port &&
                  run.ActiveJourney!.Legs.Single().Road.Tier == "gravel" && run.AutoLaps == 0, "auto did not replan the return");
            Near(run.RemainingTravelDays, CrossingKm / (Base * 1.25), "return ETA");
            run.CatchUp(CrossingKm / (Base * 1.25) + .125);
            Check(run.AutoLaps == 1 && run.CityId == Port && run.Destination == Town, "auto lap boundary");
            Near(run.LegKmElapsed, .125 * Base * 1.25, "next auto lap");
        }
        Check(copy.Save() == sim.Save(), "reloaded auto route diverged");
        Console.WriteLine("PASS R1 automatic route: faster detour, replanned return, lap and mid-trip save");
    }

    // Two identical buyers and one cheap producer. The only advantage is travel time.
    // Let the actual company consider destinations once while unfunded to prime its own cache.
    public static void RivalChoice(Balance live)
    {
        var buyer = live.Cities[Town] with { Prod = new() { ["grain"] = 12 } };
        var seller = live.Cities[Port] with { Prod = new() { ["salt"] = 12 }, PriceLevel = new() { ["salt"] = .25 } };
        var triangle = Timed(live) with {
            Cities = new(live.Cities) { [Port] = seller, [Via] = buyer, [Town] = buyer },
            Routes = [new(Port, Via, 140.625), new(Via, Town, 140.625)],
            Travel = live.Travel with { Links = [new(Port, Via, "dirt"), new(Via, Town, "dirt"), new(Port, Town, "none")] },
            Rivals = [live.Rivals[0] with { StartCity = Port, StartingCash = 0, Reserve = 0,
                PriceError = 0, ReachLegs = 0, Depth = false, Ambition = 0, PlanResupply = false }]
        };
        foreach (var fast in new[] { false, true })
        {
            var world = new Simulation(triangle, "tiel");
            var company = world.Rivals.Single();
            company.Act();
            Check(company.Sim.Destination == null && company.Sim.CargoCount == 0, "rival cache fixture");
            if (fast) for (int i = 0; i < 4; ++i) Step(world, Port, Town, 1);
            company.Sim.DebugSetCash(1_000);
            company.Act();
            Check(company.Sim.Quantity("salt") > 0 && company.Sim.Destination == (fast ? Town : Via) &&
                  company.Sim.ActiveJourney!.Legs.Single().Road.Tier == (fast ? "imperial" : "dirt"),
                  $"rival did not rank buyers by current time (imperial={fast})");
        }
        Console.WriteLine("PASS R1 rival AI: identical buyers, cached decision changes only with travel time");
    }

    public static void Rival(Balance live)
    {
        var rules = Timed(live) with { RivalMeet = null, Rivals = [live.Rivals[0] with { StartCity = Town }] };
        var sim = new Simulation(rules, Port);
        var rival = sim.Rivals.Single().Sim;
        var outside = new Simulation(rules, Port);
        var untouched = outside.Save();
        Path(rival, true, "dirt", 281.25 / Base);
        Step(sim, Port, Town, 1);
        Path(rival, false, "dirt", CrossingKm / Base);
        Check(sim.BeginTravel(Town) && rival.BeginTravel(Port), "opposing departures");
        sim.AdvanceTime(.5);
        var playerSpot = sim.Spot;
        var rivalSpot = rival.Spot;
        Step(sim, Town, Port, 1);
        Step(sim, Port, Town, 1);
        Check(sim.Spot == playerSpot && rival.Spot == rivalSpot, "tier move displaced a caravan");
        CheckNetwork(sim, sim.Save());
        var copy = RoundTrip(sim);
        foreach (var world in new[] { sim, copy })
        {
            var ai = world.Rivals.Single().Sim;
            Check(ai.WorldRoutes.ToHashSet().SetEquals(world.WorldRoutes), "rival did not share current world");
            foreach (var caravan in new[] { world, ai })
            {
                Check(caravan.ActiveJourney!.Legs.Single().Road.Tier == "paved" && caravan.TravelRate == 1.5, "stale opposing leg");
                var days = (CrossingKm - Base * .5) / (Base * 1.5);
                Near(caravan.RemainingTravelDays, days, "shared on-road ETA");
                Check(caravan.TravelDaysLeft == Math.Ceiling(days), "stale rounded rival ETA");
            }
            Step(world, Town, Port, 1);
            world.AdvanceTime(.25);
            Near(ai.LegKmElapsed, Base * (.5 + 2 * .25), "rival movement on imperial road");
            Near(world.LegKmElapsed, ai.LegKmElapsed, "shared speed after reload");
        }
        Check(copy.Save() == sim.Save() && outside.Save() == untouched, "shared map leaked across loads");
        var bad = JsonNode.Parse(sim.Save())!;
        bad["Rivals"]![0]!["State"]!["Legs"]![0]!["Tier"] = "paved";
        Reject(() => Simulation.Load(rules, bad.ToJsonString()), "stale nested rival leg");
        Console.WriteLine("PASS R1 rival: shared planner and moving legs, immediate ETA, isolated loads and nested validation");
    }
}
