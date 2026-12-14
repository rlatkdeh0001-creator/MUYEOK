using Muyeok.Core;

internal static class LogisticsTests
{
    const string A = "lindenau", B = "nordheim", C = "kaltenbrunn";
    const double Epsilon = 1e-6;

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("R2 logistics: " + reason);
    }

    public static void Run(Balance live)
    {
        var rules = live with {
            Rivals = [], RivalMeet = null,
            Travel = live.Travel with { Progression = live.Travel.Progression! with { NpcPoints = 0 } },
            Encounters = live.Encounters with { ChancePerDay = new() },
            Supply = live.Supply with { PerHorseMonth = 0, PerPersonMonth = 0 },
            PriceModel = live.PriceModel with { Events = null, Noise = null }
        };
        Sales(rules);
        SharedMarket(rules, live.Rivals[0]);
        Turns(rules);
        Arrivals(rules);
        var herd = new StartParty(Enumerable.Repeat("normal", 110).ToArray(), 1);
        Arrivals(rules with { Player = rules.Player with { StartParty = herd } });
        Console.WriteLine("PASS R2 logistics: imported lots, shared merchants, turns, waypoints and 29/30 arrivals across reload");
    }

    static void Arrive(Simulation sim, string city, Simulation? clock = null)
    {
        (clock ?? sim).AdvanceTime(sim.RemainingTravelDays + Epsilon);
        Check(sim.CityId == city && sim.Destination == null, $"expected arrival at {city}");
    }

    static Simulation Reload(Simulation sim)
    {
        var save = sim.Save();
        var copy = Simulation.Load(sim.Rules, save);
        Check(copy.Save() == save, "save/load/save mismatch");
        return copy;
    }

    static void Gauges(Simulation sim, string destination, int points, string reason)
    {
        foreach (var city in sim.Rules.Cities.Keys)
        {
            var actual = sim.Market.Roads.Progress!.Gauge(city);
            var expected = city == destination ? points : 0;
            Check(actual == expected, $"{reason}: {city} gauge {actual} != {expected}");
        }
    }

    static void Sales(Balance rules)
    {
        // Glass is an industrial good, but NOT one of the seven road materials.
        foreach (var (good, from, to, points) in new[] {
            ("salt", "salzbrueck", "ostheim", 1), ("glass", "waldheim", "seeheim", 1),
            ("silica", "seeheim", "waldheim", 5), ("logs", "waldheim", A, 5),
            ("wood", "holzhafen", "waldheim", 5), ("stone", "torburg", "westheim", 5),
            ("lime", "westheim", "wiesental", 5), ("clay", "ostheim", A, 5), ("brick", "ostheim", A, 5)
        })
        {
            var sim = new Simulation(rules, from);
            var market = sim.Market;
            if (good is "glass" or "brick" or "lime") Check(market.IsSellOnly(to, good), $"{good} side market");
            if (good is "silica" or "stone") Check(market.IsWorkshopInput(to, good), $"{good} workshop");
            Check(sim.Trade(good, true, 3).Units == 3, $"{good} purchase");
            Gauges(sim, from, 0, $"{good} purchase");
            Check(sim.Trade(good, false, 1).Units == 1, $"{good} local resale");
            Gauges(sim, from, 0, $"{good} local resale");
            Check(sim.BeginDirectTravel(to), $"{good} departure");
            Arrive(sim, to);
            var stock = market.SellStock(to, good);
            var quote = sim.Quote(good, false, 0);
            Gauges(sim, to, 0, $"{good} quote");
            Check(quote.Units == 2 && sim.Trade(good, false, 3).Failure == TradeFailure.NoCargo &&
                  sim.Quantity(good) == 2 && market.SellStock(to, good) == stock, $"{good} quote or rejected sale");
            Gauges(sim, to, 0, $"{good} rejected sale");
            Check(sim.Trade(good, false, 0) == quote && sim.Quantity(good) == 0 &&
                  market.SellStock(to, good) == stock + 2, $"{good} delivery");
            Gauges(sim, to, 2 * points, $"{good} delivery");
        }
    }

    static void SharedMarket(Balance rules, RivalRules rival)
    {
        var world = new Simulation(rules with { Rivals = [rival with { StartCity = A }] }, A);
        var company = world.Rivals.Single().Sim;
        var extra = world.RoadCheckMerchant(A);
        foreach (var (trader, n) in new[] { (company, 1), (extra, 2) })
        {
            Check(trader.Trade("grain", true, 2).Units == 2 && trader.BeginDirectTravel(B), "shared departure");
            Passages(world, n - 1);
            Arrive(trader, B, trader == company ? world : trader);
            Passages(world, n);
            // Sell one local and two imported units in the same order.
            Check(trader.Trade("grain", true, 1).Units == 1 && trader.Trade("grain", false, 3, allowLoss: true).Units == 3,
                  "mixed-origin grain sale");
            Gauges(world, B, 2 * n, $"merchant {n} mixed sale");
        }
        var copy = Reload(world);
        Passages(copy, 2);
        Gauges(copy, B, 4, "shared market after reload");
    }

    static void Turns(Balance rules)
    {
        var sim = new Simulation(rules, A);
        Check(sim.BeginDirectTravel(B) && sim.ChangeDestination(A) && sim.Destination == null, "cancel at departure");
        Passages(sim, 0);
        Check(sim.BeginDirectTravel(B), "turn fixture");
        sim.AdvanceTime(sim.RemainingTravelDays / 2);
        Check(sim.ChangeDestination(A), "turn back");
        sim.AdvanceTime(sim.RemainingTravelDays / 2);
        var copy = Reload(sim);
        Arrive(sim, A);
        Passages(sim, 0);
        Check(copy.ChangeDestination(C) && copy.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([B, C]), "turn forward again");
        Passages(copy, 0);
        copy.AdvanceTime(copy.EstimateDays(copy.ActiveJourney!.Legs[0]) + Epsilon);
        Check(copy.LegIndex == 1 && copy.Destination == C, "missed intermediate B");
        Passages(copy, 1);
        Arrive(copy, C);
        Passages(copy, 1);

        // The last endpoint now differs from the original departure city C.
        Check(copy.BeginTravel(A) && copy.ActiveJourney!.Legs.Select(l => l.B).SequenceEqual([B, A]), "return via B");
        copy.AdvanceTime(copy.EstimateDays(copy.ActiveJourney!.Legs[0]) + .25);
        Check(copy.LegIndex == 1 && copy.ChangeDestination(B), "reverse after waypoint");
        copy = Reload(copy);
        Arrive(copy, B);
        Passages(copy, 1);
    }

    static string Tier(Simulation sim) => sim.WorldRoutes.Single(r => r.A == A && r.B == B).Tier;

    static void Passages(Simulation sim, int expected)
    {
        Check(Tier(sim) == "none", $"expected unbuilt border at {expected} passages");
        var progress = sim.Market.Roads.Progress!;
        var ab = progress.Passages(A, B);
        var ba = progress.Passages(B, A);
        Check(ab == expected && ba == expected, $"{sim.Animals} animals: passages {ab}/{ba}, expected {expected}");
    }

    static void Arrivals(Balance rules)
    {
        var sim = new Simulation(rules, A);
        Check(sim.Horses.SequenceEqual(rules.Player.StartParty!.Horses) && sim.Wagons == rules.Player.StartParty.Wagons, "party fixture");
        for (int i = 1; i <= 29; ++i)
        {
            var to = i % 2 == 1 ? B : A;
            Check(sim.BeginDirectTravel(to), $"departure {i}");
            Passages(sim, i - 1);
            Arrive(sim, to);
            Passages(sim, i);
        }
        Check(sim.BeginDirectTravel(A), "departure 30");
        sim.CatchUp(sim.RemainingTravelDays - Epsilon);
        Check(sim.Destination == A && sim.RemainingKm > 0, "early arrival 30");
        var copy = Reload(sim);
        foreach (var run in new[] { sim, copy })
        {
            Passages(run, 29);
            run.AdvanceTime(run.RemainingTravelDays);
            Check(run.CityId == A && run.Destination == null, "missed arrival 30");
            Check(Tier(run) == "dirt", "arrival 30 did not build dirt");
            Gauges(run, A, 0, "travel without trade");
        }
        Check(copy.Save() == sim.Save(), "arrival 30 diverged after reload");
    }
}

namespace Muyeok.Core
{
    public sealed partial class Simulation
    {
        // An additional merchant on this market, not a registered rival or a second world.
        internal Simulation RoadCheckMerchant(string city) => new(Rules, city, 17, Market, Stables, Rules.Player.StartingCash);
    }
}
