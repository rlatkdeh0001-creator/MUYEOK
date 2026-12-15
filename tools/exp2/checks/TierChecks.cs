using System.Text.Json.Nodes;
using Muyeok.Core;

internal static class TierChecks
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception("Road tiers: " + reason);
    }

    public static void Run(Balance rules, string dataPath, Balance legacy)
    {
        var data = JsonNode.Parse(File.ReadAllText(dataPath))!;
        var travel = data["travel"]!;
        Check(travel["links"] is JsonArray, "missing per-link tier data");
        var links = travel["links"]!.AsArray();
        var roads = rules.Routes.Select(r => (r.A, r.B)).ToHashSet();
        var graph = rules.TravelRoutes.ToDictionary(r => (r.A, r.B));
        Check(links.Count == graph.Count && links.Count > roads.Count && roads.Count == 36 && graph.Count == 67,
            "missing roads or unbuilt borders");
        Check(travel["dirt"]!["speed_mult"]!.GetValue<double>() == 1 &&
              travel["offroad"]!["speed_mult"]!.GetValue<double>() == .5, "wrong speed factors");
        var expected = new Dictionary<(string, string), string>();
        foreach (var link in links)
        {
            var a = (string)link!["a"]!;
            var b = (string)link["b"]!;
            var dirt = roads.Contains((a, b));
            var tier = dirt ? "dirt" : "none";
            Check((string)link["tier"]! == tier && graph[(a, b)].Tier == tier && graph[(a, b)].Offroad == !dirt, $"{a}/{b} tier");
            if (!dirt)
            {
                var p = rules.Map!.Cities[a];
                var q = rules.Map.Cities[b];
                var dx = p[0] - q[0];
                var dz = p[1] - q[1];
                Check(Math.Abs(graph[(a, b)].Km - 1.2 * Math.Sqrt(dx * dx + dz * dz)) < 1e-9, $"{a}/{b} physical km");
            }
            expected.Add((a, b), tier);
        }
        var old = new Simulation(legacy, "tiel", 203).Save();
        Check(JsonNode.Parse(old)!["RoadTiers"] is null && Simulation.Load(legacy, old).Save() == old, "v3 format drift");
        var fresh = new Simulation(rules, "tiel", 203);
        var idle = fresh.Save();
        var state = JsonNode.Parse(idle)!;
        Check(Simulation.IsCurrentSave(idle) && Simulation.IsCurrentSave(idle, rules.SaveVersion) &&
              !Simulation.IsCurrentSave(old, rules.SaveVersion) && !Simulation.IsCurrentSave(idle, legacy.SaveVersion),
              "version preflight disagrees with saved world");
        Check((int)state["Version"]! == 4 && state["RoadTiers"] is JsonArray, "no network in idle save");
        var tiers = state["RoadTiers"]!.AsArray();
        Check(tiers.Count == graph.Count, "tier count");
        foreach (var row in tiers)
        {
            var key = ((string)row!["A"]!, (string)row["B"]!);
            Check(expected.Remove(key, out var tier) && tier == (string)row["Tier"]!, "missing/changed/duplicate tier");
        }
        Check(Simulation.Load(rules, idle).Save() == idle, "idle roundtrip");
        void Reject(string save, string reason)
        {
            try { Simulation.Load(rules, save); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Road tiers: accepted {reason}");
        }
        Reject(old, "old version");
        var refused = false;
        try { Simulation.Load(legacy, idle); }
        catch (InvalidDataException) { refused = true; }
        Check(refused, "v3 world accepted a v4 save");
        static Simulation Replay(Balance world)
        {
            var run = new Simulation(world, "mittelfeld", 2026);
            Check(run.BeginDirectTravel("ostheim"), "crossing missing");
            run.CatchUp(3.25);
            var mid = run.Save();
            var other = JsonNode.Parse(mid)!["Rivals"]![0]!["State"]!;
            Check(other["RoadTiers"] == null && other["Legs"] is JsonArray { Count: > 0 } moving &&
                  moving.All(l => l!["Tier"]?.GetValue<string>() is "dirt" or "none"), "shared rival tier or duplicate map");
            var copy = Simulation.Load(world, mid);
            Check(copy.Save() == mid, "moving world roundtrip");
            foreach (var span in new[] { 26.75, 330, 360 })
            {
                run.CatchUp(span);
                copy.CatchUp(span);
                Check(copy.Save() == run.Save(), $"loaded live world diverged at day {run.Day}");
            }
            return run;
        }
        // A non-trading player must still pay for food. Keep this terminal replay AND the full horizon.
        var waiting = Replay(rules);
        Check(waiting.Bankrupt && waiting.NegativeDays == rules.Finance.BankruptcyNegativeDays &&
              waiting.CityId == "ostheim" && waiting.Day < 720, "idle bankruptcy not preserved");
        var run = Replay(rules with { Player = rules.Player with { StartingCash = 1_000_000m } });
        Check(run.Day == 720 && run.CityId == "ostheim" && !run.Bankrupt, "live save replay ended early");
        Console.WriteLine($"PASS EXP2 live save: player + rival, default bankruptcy day {waiting.Day}, funded replay through 30/360/720");
        var duplicate = JsonNode.Parse(idle)!;
        duplicate["RoadTiers"]![1] = duplicate["RoadTiers"]![0]!.DeepClone();
        Reject(duplicate.ToJsonString(), "duplicate tier");
        tiers[0]!["Tier"] = "gravel";
        Reject(state.ToJsonString(), "unavailable tier");
        tiers.RemoveAt(0);
        Reject(state.ToJsonString(), "partial network");
        state.AsObject().Remove("RoadTiers");
        Reject(state.ToJsonString(), "absent network");
        Check(!Simulation.IsCurrentSave(state.ToJsonString()) && !Simulation.IsCurrentSave(old, 4) &&
              Simulation.IsCurrentSave(old, 3) && Simulation.IsCurrentSave(old), "reject missing network, preserve fixture support");
        Console.WriteLine($"PASS tiers: {roads.Count} dirt and {graph.Count - roads.Count} none, idle save, malformed saves and v3 isolation");

        var quiet = rules with { PriceModel = rules.PriceModel with { Noise = null, Events = null },
            Encounters = rules.Encounters with { ChancePerDay = new() }, Rivals = [] };
        foreach (var edge in graph.Values)
        {
            var offroad = edge.Offroad;
            foreach (var (a, b) in new[] { (edge.A, edge.B), (edge.B, edge.A) })
            {
                var sim = new Simulation(quiet, a, 44);
                var tier = offroad ? "none" : "dirt";
                var rate = offroad ? .5 : 1;
                Check(sim.BeginDirectTravel(b) && sim.TravelRate == rate && sim.RemainingKm == edge.Km, $"{a} -> {b} rate");
                sim.AdvanceTime(.25);
                var saved = sim.Save();
                var leg = JsonNode.Parse(saved)!;
                Check((string)leg["Legs"]![0]!["Tier"]! == tier, "active leg missing tier");
                var reloaded = Simulation.Load(quiet, saved);
                Check(reloaded.Save() == saved && reloaded.TravelRate == rate, "active leg changed after load");
                reloaded.CatchUp(.25);
                sim.CatchUp(.25);
                Check(reloaded.Save() == sim.Save() && Math.Abs(reloaded.LegKmElapsed - 12.5 * rate) < 1e-9, "offline drift");
                leg["Legs"]![0]!["Tier"] = offroad ? "dirt" : "none";
                Reject(leg.ToJsonString(), "tier mismatched with network");
                leg["Legs"]![0]!["A"] = "unknown";
                Reject(leg.ToJsonString(), "unknown origin");
            }
        }
        Console.WriteLine("PASS tiers: both directions, active legs, speed, offline continuation and inconsistent leg rejection");
    }
}
