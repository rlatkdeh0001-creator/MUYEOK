using System.Text.Json;
using Muyeok.Core;

// In-memory graph: three fixture cities form a triangle; only A–B is an unpaved border.
static class RouteChecks
{
    const string A = "tiel", B = "eisenburg", C = "kornfeld";
    const double AB = 60.6; // hypot(30.3, 40.4) × 1.2

    static void Check(bool value, string reason)
    {
        if (!value) throw new Exception("EXP2 routes: " + reason);
    }

    static void Near(double actual, double expected, string reason) =>
        Check(Math.Abs(actual - expected) < 1e-8, $"{reason}: {actual} != {expected}");

    static Balance Triangle(Balance rules)
    {
        const string travel = """
            {"base_km_per_day":25,"size_penalty":{"free_animals":100,"penalty_per_extra":0.01,"min_mult":0.01},
             "offroad":{"distance_mult":1.2,"speed_mult":0.5},"dirt":{"speed_mult":1.0},
             "links":[{"a":"tiel","b":"kornfeld","tier":"dirt"},{"a":"kornfeld","b":"eisenburg","tier":"dirt"},
                      {"a":"tiel","b":"eisenburg","tier":"none"}]}
            """;
        var cities = new Dictionary<string, double[]>(rules.Map!.Cities) { [A] = [0, 0], [B] = [30.3, 40.4] };
        return rules with
        {
            Travel = JsonSerializer.Deserialize<TravelRules>(travel, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower })!,
            Map = rules.Map with { Cities = cities }, Routes = [new(A, C, 50), new(C, B, 50)],
            MountainRoutes = [], DesertRoutes = [], Rivals = [],
            Encounters = rules.Encounters with { ChancePerDay = new() },
            PriceModel = rules.PriceModel with { Events = null, Noise = null },
            Supply = rules.Supply with { PerHorseMonth = 0, PerPersonMonth = 0 }
        };
    }

    static void Invalid(Balance rules, string reason)
    {
        try { _ = rules.TravelRoutes; }
        catch (InvalidDataException) { return; }
        throw new Exception("EXP2 routes: accepted " + reason);
    }

    static void TimedRoutes(Balance graph, Balance fixture)
    {
        var direct = new Simulation(graph, A);
        Check(direct.FindRoute(B) is { TotalKm: 100 } path && path.Legs[0].B == C,
            "100 paved km beat 60.6 km at half speed");
        Check(direct.BeginDirectTravel(B) && direct.TravelDaysLeft == 5, "direct option still takes the slower link");
        Near(direct.TravelRate, 0.5, "unpaved rate");
        Check(direct.SetManual(true), "manual driving");
        direct.AdvanceTime(0.5);
        Near(direct.LegKmElapsed, 12.5, "manual multiplier on unpaved km");
        direct.CatchUp(1);
        Near(direct.LegKmElapsed, 25, "manual driving turns off offline");

        var mixed = new Simulation(graph with { Routes = [new(B, C, 52.5)],
            Travel = graph.Travel with { Links = [new(B, C, "dirt"), new(A, B, "none")] } }, A);
        Check(mixed.BeginTravel(C) && mixed.TravelDaysLeft == 7, "mixed estimate must sum leg times");
        Near(mixed.RemainingKm, AB + 52.5, "mixed distance");
        mixed.AdvanceTime(1);
        Check(mixed.TravelDaysLeft == 6, "remaining mixed days");
        mixed.AdvanceTime(AB / 12.5 - 1);
        Check(mixed.LegIndex == 1 && mixed.TravelDaysLeft == 3 && mixed.LastSeen[B].Day == 4, "fractional waypoint");
        Near(mixed.TravelRate, 1, "normal road speed restored");
        mixed.AdvanceTime(52.5 / 25 - 0.001);
        Check(mixed.Destination == C, "not early");
        mixed.AdvanceTime(0.001);
        Check(mixed.CityId == C && mixed.Destination is null, "on-time arrival");

        var turn = new Simulation(graph with { Routes = [new(A, C, 75), new(C, B, 55)] }, A);
        Check(turn.BeginTravel(B), "shorter time via border");
        turn.AdvanceTime(23.5 / 12.5);
        var before = turn.Save();
        var preview = turn.PreviewReroute(C)!;
        Check(preview.Legs[0].B == A && before == turn.Save(), "reverse is faster even though physically longer; preview is read only");
        Near(preview.TotalKm, 98.5, "reroute length");
        Check(turn.ChangeDestination(C) && turn.TravelDaysLeft == 5, "partial reverse cost");
        Near(turn.Spot!.Value.Km, AB - 23.5, "offset in reverse");
        Near(turn.TravelRate, 0.5, "reverse keeps offroad");
        Check(turn.TriggerEncounter("medium") && turn.PendingEncounter!.NearCity == A, "encounter uses whole road, not partial leg");

        var mountain = graph with { Routes = [new(A, C, 70), new(C, B, 70)], MountainRoutes = [[B, A]],
            Player = graph.Player with { StartingCash = 10000 } };
        var wagon = new Simulation(mountain, A);
        Check(wagon.FindRoute(B)!.Legs.Single().Offroad, "border faster before buying a wagon");
        Check(wagon.Purchase("wagon", "wagon") == PurchaseFailure.None && wagon.FindRoute(B)!.Legs.Count == 2,
            "plan must refresh after wagon purchase");
        Check(wagon.BeginDirectTravel(B) && wagon.TravelDaysLeft == 8, "direct mountain crossing");
        Near(wagon.TravelRate, 0.9 * 0.7 * 0.5, "wagon × mountain × offroad");

        var weather = new Simulation(graph with { PriceModel = fixture.PriceModel,
            Cities = new(graph.Cities) { [C] = graph.Cities[C] with { Realm = "morkia" } } }, A);
        Check(weather.FindRoute(B)!.Legs.Count == 2, "normal conditions");
        weather.Market.StartEvent("morkia", "harsh_winter", 30);
        Check(weather.FindRoute(B)!.Legs.Single().Offroad, "detour now slower in winter");
        weather.Market.EndEvent("morkia", "harsh_winter");
        Check(weather.FindRoute(B)!.Legs.Count == 2, "route restored after thaw");
        Console.WriteLine("PASS EXP2 routes: travel time, manual, offline, mixed ETA, rerouting, encounter, terrain and weather");
    }

    public static void SaleDistance(Balance live)
    {
        const string start = "salzbrueck", end = "sandburg";
        var calm = live with { Rivals = [], Encounters = live.Encounters with { ChancePerDay = new() },
            PriceModel = live.PriceModel with { Events = null, Noise = null } };
        var km = double.Hypot(356.25 - 330, 150 - 337.5) * 1.2;
        foreach (var direct in new[] { false, true })
        {
            var sale = new Simulation(calm, start);
            Check(sale.Trade("salt", true, 1).Units == 1, "buy salt at Salzbrueck");
            Check(direct ? sale.BeginDirectTravel(end) : sale.BeginTravel(end), "depart with salt");
            Near(sale.RemainingKm, direct ? km : 281.25, "direct vs faster via Suedufer");
            sale.CatchUp(20);
            if (direct)
            {
                Check(sale.Hungry && sale.Destination == end, "unprovisioned crossing should still be in progress");
                Near(sale.TravelRate, 0.5 * 0.5, "hunger stacks with the crossing penalty");
                sale.CatchUp(14);
            }
            Check(sale.CityId == end && sale.Destination == null, $"arrival direct={direct}: {sale.CityId} -> {sale.Destination}, {sale.RemainingKm} km left");
            var sold = sale.Trade("salt", false, 1);
            Check(sold.Units == 1, $"sell salt at Sandburg: direct={direct}, {sold}");
            var merit = 18 * km / 125;
            Near(sale.SkillXp["조미료"], merit, "sale uses shortest km, not travel time");
            Near(sale.Invest[start], merit * 0.3, "origin investment");
            Near(sale.Invest[end], merit * 0.7, "destination investment");
        }
        Console.WriteLine("PASS EXP2 merit: shortest km for both direct crossing and faster detour");
    }

    public static void Run(Balance rules)
    {
        var graph = Triangle(rules);
        var sim = new Simulation(graph, A);
        Check(sim.BeginDirectTravel(B), "declared border must be directly traversable");
        Near(sim.RemainingKm, AB, "physical border length");
        Check(new Simulation(graph, B).BeginDirectTravel(A), "reverse border");
        Check(!new Simulation(graph, A).BeginDirectTravel("tamast"), "no arbitrary direct links");
        Console.WriteLine("PASS EXP2 routes: only declared borders, both directions and physical km");

        Check(graph.Routes.Length == 2 && graph.TravelRoutes.Length == 3 &&
            graph.TravelRoutes.Count(r => r.Offroad) == 1, "built roads distinct from travel graph");
        var offroad = graph.Travel.Offroad!;
        Balance With(OffroadRules o) => graph with { Travel = graph.Travel with { Offroad = o } };
        Balance Append(RoadLink link) => graph with { Travel = graph.Travel with { Links = [..graph.Travel.Links!, link] } };
        Invalid(Append(new(B, A, "none")), "reversed duplicate");
        Invalid(Append(new(C, A, "none")), "built road repeated as a border");
        Invalid(Append(new(B, B, "none")), "self-loop");
        Invalid(Append(new(A, "unknown", "none")), "unknown city");
        Invalid(Append(new(A, null!, "none")), "incomplete pair");
        Invalid(Append(new(A, "tamast", "gravel")), "tier not enabled in EXP2");
        Invalid(graph with { Travel = graph.Travel with { Links = [new(A, B, "none")] } }, "missing built road tier");
        Invalid(With(offroad with { SpeedMult = 0 }), "zero speed");
        Invalid(With(offroad with { DistanceMult = double.NaN }), "non-finite distance multiplier");
        Invalid(graph with { Map = null }, "missing coordinates");
        Invalid(graph with { Map = graph.Map! with { Cities = new(graph.Map!.Cities) { [B] = [0, 0] } } }, "coincident cities");
        Console.WriteLine("PASS EXP2 routes: malformed border data rejected; roads stay separate");

        TimedRoutes(graph, rules);
    }
}
