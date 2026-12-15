using Muyeok.Core;

internal static partial class Spacing
{
    static void Movement(Balance rules, Dictionary<(string, string), Edge> edges, Dictionary<(string, string), Edge[]> paths)
    {
        foreach (var edge in edges.Values) Replay(rules, [edge], direct: true);
        Console.WriteLine($"PASS spacing travel: {edges.Count} directed crossings, midpoint v4, offline replay through arrival");
        Replay(rules, paths[("tiel", "tamast")], direct: false);
        Replay(rules, paths[("tamast", "tiel")], direct: false);
        var mixed = paths.Values.First(path => path.Any(e => e.Speed != path[0].Speed));
        Replay(rules, mixed, direct: false);
    }

    // No fixed trip-duration target. Compare movement on both sides of every boundary
    // against the raw survey and tier rates, including waypoints after a speed change.
    static void Replay(Balance rules, Edge[] legs, bool direct)
    {
        const double margin = 1e-7; // bracket a waypoint, avoiding a floating-point equality dependency
        var origin = legs[0].A;
        var end = legs[^1].B;
        var sim = new Simulation(rules, origin);
        Check(direct ? sim.BeginDirectTravel(end) : sim.BeginTravel(end), $"departure {origin}->{end}");
        var plan = sim.ActiveJourney!;
        Check(plan.Legs.Count == legs.Length && plan.Destination == end, $"plan {origin}->{end}");
        Near(plan.TotalKm, legs.Sum(e => e.Km), "planned km");
        Near(sim.RemainingTravelDays, legs.Sum(e => e.Days), "departure ETA");
        // Leave the original untouched by reloads. The other branch reloads at *every*
        // midpoint and continues across the waypoint into the next leg before saving again.
        Simulation? loaded = null;
        for (var i = 0; i < legs.Length; i++)
        {
            var edge = legs[i];
            var key = $"{origin}->{end} leg {i}: {edge.A}->{edge.B}";
            edge.Verify(plan.Legs[i].Road);
            var toMidpoint = edge.Days / 2 - (i == 0 ? 0 : margin);
            sim.AdvanceTime(toMidpoint);
            loaded?.CatchUp(toMidpoint);
            Check(sim.Destination == end && sim.LegIndex == i && sim.Spot is { } spot &&
                spot.A == edge.A && spot.B == edge.B && !sim.Hungry && !sim.Bankrupt, $"midpoint {key}");
            Near(sim.LegKmElapsed, edge.Km / 2, $"physical progress {key}");
            Near(sim.RemainingKm, edge.Km / 2 + legs.Skip(i + 1).Sum(e => e.Km), $"remaining distance {key}");
            Near(sim.RemainingTravelDays, edge.Days / 2 + legs.Skip(i + 1).Sum(e => e.Days), $"ETA {key}");
            Near(sim.TravelRate * rules.Travel.BaseKmPerDay, edge.Speed, $"rate {key}");

            var save = loaded?.Save() ?? sim.Save();
            Check(loaded == null || sim.Save() == save, $"replay into next leg {key}");
            Check(Simulation.IsCurrentSave(save, 4), $"expected v4 {key}");
            loaded = Simulation.Load(rules, save);
            Check(loaded.Save() == save && loaded.Spot == sim.Spot, $"midpoint restore {key}");
            var untilJustBefore = edge.Days / 2 - margin;
            sim.AdvanceTime(untilJustBefore);
            loaded.CatchUp(untilJustBefore);
            Check(sim.LegIndex == i && sim.Destination == end && !sim.LastSeen.ContainsKey(edge.B), $"early arrival {key}");
            Near(edge.Km - sim.LegKmElapsed, margin * edge.Speed, $"approach {key}");
            Check(loaded.Save() == sim.Save(), $"pre-boundary replay {key}");
            sim.AdvanceTime(2 * margin);
            loaded.CatchUp(2 * margin);
            Check(sim.LastSeen.ContainsKey(edge.B) && loaded.Save() == sim.Save(), $"waypoint or replay {key}");
            if (edge.Tier == "none")
                Check(loaded.Market.Roads.Progress?.Passages(edge.A, edge.B) == 1, $"crossing count {key}");
            if (i + 1 < legs.Length)
            {
                Check(sim.LegIndex == i + 1 && sim.Destination == end && sim.CityId == origin, $"waypoint {key}");
                Near(sim.LegKmElapsed, margin * legs[i + 1].Speed, $"next leg {key}");
            }
        }
        Check(sim.CityId == end && sim.ActiveJourney == null && sim.RemainingKm == 0 && sim.TravelDaysLeft == 0 &&
            loaded?.CityId == end && loaded.ActiveJourney == null && loaded.TravelDaysLeft == 0,
            $"arrival {origin}->{end}");
        if (!direct) Console.WriteLine($"PASS spacing multi-leg v4 replay: {origin}->{string.Join("->", legs.Select(e => e.B))}");
    }

    // Compare same-schema surveys. The bridge owns slot separation and backup; see tools/spacing/guard.
    static void Legacy(Balance original, Balance candidate)
    {
        var current = candidate.TravelRoutes.ToDictionary(r => (r.A, r.B));
        bool Changed(Route r) => current[(r.A, r.B)].Km != r.Km;
        var changed = original.TravelRoutes.Where(Changed).ToArray();
        Console.WriteLine($"DIAG 733b52c v4 changed exact lengths: {changed.Length}/{current.Count}");
        void Probe(string label, Simulation source)
        {
            var save = source.Save();
            Check(Simulation.IsCurrentSave(save, 4) && Simulation.Load(original, save).Save() == save,
                $"733b52c source control {label}");
            var header = Simulation.IsCurrentSave(save, candidate.SaveVersion);
            try
            {
                var restored = Simulation.Load(candidate, save);
                Console.WriteLine($"DIAG 733b52c v4 {label}: header={header} load=OK identical={restored.Save() == save}");
            }
            catch (InvalidDataException ex) when (changed.Length > 0)
            {
                Console.WriteLine($"DIAG 733b52c v4 {label}: header={header} load=REJECT ({ex.Message})");
            }
        }
        var trip = new Simulation(original, "tiel");
        Probe("idle", trip);
        Check(trip.BeginTravel("tamast"), "733b52c Tiel departure");
        trip.AdvanceTime(.25);
        Check(trip.LegKmElapsed > 0, "733b52c multi-leg in transit");
        Probe("tiel->tamast", trip);
        // A stationary player can also carry old road lengths in a nested rival save.
        var idle = new Simulation(original, "tiel");
        var rival = idle.Rivals[0].Sim;
        Check(rival.BeginTravel("tamast"), "733b52c rival departure");
        idle.AdvanceTime(.25);
        Check(idle.ActiveJourney == null && rival.LegKmElapsed > 0, "733b52c rival-only transit");
        Probe($"idle player, rival {rival.CityId}->tamast", idle);
        foreach (var offroad in new[] { false, true })
        {
            var edge = changed.FirstOrDefault(r => r.Offroad == offroad) ?? original.TravelRoutes.First(r => r.Offroad == offroad);
            var sim = new Simulation(original, edge.A);
            Check(sim.BeginDirectTravel(edge.B), "733b52c direct departure");
            sim.AdvanceTime(.25);
            Check(sim.LegKmElapsed > 0, "733b52c direct in transit");
            Probe($"{edge.Tier} {edge.A}->{edge.B}", sim);
        }
    }
}
