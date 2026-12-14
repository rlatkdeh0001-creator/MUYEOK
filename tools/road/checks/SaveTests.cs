using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    static Simulation RoundTrip(Simulation sim)
    {
        var saved = sim.Save();
        var copy = Simulation.Load(sim.Rules, saved);
        Check(saved == copy.Save(), $"save/load/save diverged {sim.CityId} -> {sim.Destination} day {sim.Day}");
        return copy;
    }

    static void CheckNetwork(Simulation sim, string saved)
    {
        var state = JsonNode.Parse(saved)!;
        Check((int)state["Version"]! == 4 && state["RoadTiers"] is JsonArray { Count: 67 }, "v4 network");
        var expected = sim.WorldRoutes.ToDictionary(r => (r.A, r.B), r => r.Tier);
        foreach (var row in state["RoadTiers"]!.AsArray())
        {
            var key = ((string)row!["A"]!, (string)row["B"]!);
            Check(expected.Remove(key, out var tier) && tier == (string)row["Tier"]!, $"missing, duplicate or changed tier {key}");
        }
        Check(expected.Count == 0, "partial root map");
        foreach (var rival in state["Rivals"]!.AsArray())
            Check(!rival!["State"]!.AsObject().ContainsKey("RoadTiers"), "nested rival network");
    }

    public static void Saves(Balance rules, Balance legacy)
    {
        var old = new Simulation(legacy, "tiel", 203);
        var live = new Simulation(rules, "tiel", 203);
        var v3 = old.Save();
        var v4 = live.Save();
        Check(JsonNode.Parse(v3)!["RoadTiers"] == null && Simulation.IsCurrentSave(v3) && Simulation.IsCurrentSave(v3, 3) &&
              Simulation.IsCurrentSave(v4) && Simulation.IsCurrentSave(v4, 4), "world/version preflight");
        CheckNetwork(live, v4);
        RoundTrip(old);
        RoundTrip(live);
        void Incompatible()
        {
            Check(!Simulation.IsCurrentSave(old.Save(), 4) && !Simulation.IsCurrentSave(live.Save(), 3), "cross-version preflight");
            Reject(() => Simulation.Load(rules, old.Save()), "v3 in R1");
            Reject(() => Simulation.Load(legacy, live.Save()), "v4 in legacy");
        }
        Incompatible();
        // All five levels in one save, including a demoted surveyed road and a promoted crossing.
        Step(live, "tiel", "nordheim", -1);
        Step(live, "tiel", "westheim", 1);
        for (int i = 0; i < 4; ++i) Step(live, "sandburg", "salzbrueck", 1);
        Refuse(live, "salzbrueck", "sandburg", 1);
        CheckNetwork(live, live.Save());
        var loaded = RoundTrip(live);
        Check(loaded.WorldRoutes.Select(r => r.Tier).ToHashSet().SetEquals(Tiers) &&
              loaded.WorldRoutes.ToHashSet().SetEquals(live.WorldRoutes), "restored dynamic map");
        Check(old.BeginTravel("kornfeld") && live.BeginDirectTravel("westheim"), "cross-version moving fixtures");
        old.AdvanceTime(.25);
        live.AdvanceTime(.25);
        Incompatible();
        RoundTrip(old);
        RoundTrip(live);
        void Bad(string label, Action<JsonNode> mutate)
        {
            var node = JsonNode.Parse(live.Save())!;
            mutate(node);
            Reject(() => Simulation.Load(rules, node.ToJsonString()), label);
        }
        Bad("unknown tier", n => n["RoadTiers"]![0]!["Tier"] = "asphalt");
        Bad("duplicate pair", n => n["RoadTiers"]![1] = n["RoadTiers"]![0]!.DeepClone());
        Bad("non-border pair", n => {
            n["RoadTiers"]![0]!["A"] = "tiel";
            n["RoadTiers"]![0]!["B"] = "kornfeld";
        });
        Bad("partial map", n => n["RoadTiers"]!.AsArray().RemoveAt(0));
        Bad("absent map", n => {
            n.AsObject().Remove("RoadTiers");
            Check(!Simulation.IsCurrentSave(n.ToJsonString()), "preflight accepted absent map");
        });
        Bad("rival map", n => n["Rivals"]![0]!["State"]!["RoadTiers"] = n["RoadTiers"]!.DeepClone());
        Bad("changed survey distance", n => n["Legs"]![0]!["Km"] = 1);
        Bad("negative offset", n => n["Legs"]![0]!["StartOffset"] = -1);
        Bad("past end", n => n["Legs"]![0]!["StartOffset"] = 218);
        Bad("no leg tier", n => n["Legs"]![0]!.AsObject().Remove("Tier"));
        Check(new Simulation(rules, "tiel", 203).Save() == v4, "load or rejected save polluted rules");
        Console.WriteLine("PASS R1 saves: v3/v4 isolation, five levels, root only, malformed map and leg rejection");
    }

    // Preserve EXP2's live-world replay on the active input: a terminal case alone can mask a stopped clock.
    public static void Replay(Balance rules)
    {
        Simulation Run(Balance world)
        {
            var sim = new Simulation(world, "mittelfeld", 2026);
            var initial = world.TravelRoutes.ToArray();
            Check(sim.BeginDirectTravel("ostheim"), "crossing missing");
            sim.CatchUp(3.25);
            var mid = sim.Save();
            CheckNetwork(sim, mid);
            var other = JsonNode.Parse(mid)!["Rivals"]![0]!["State"]!;
            Check(other["Legs"] is JsonArray { Count: > 0 } legs && legs.All(l =>
                Edge(sim, (string)l!["A"]!, (string)l["B"]!).Tier == (string)l["Tier"]!), "moving rival tiers");
            var copy = RoundTrip(sim);
            foreach (var span in new[] { 26.75, 330, 360 })
            {
                sim.CatchUp(span);
                copy.CatchUp(span);
                Check(copy.Save() == sim.Save(), $"loaded live world diverged at day {sim.Day}");
                Check(sim.WorldRoutes.ToHashSet().SetEquals(initial), "unrequested tier change");
            }
            return sim;
        }
        var waiting = Run(rules);
        Check(waiting.Bankrupt && waiting.NegativeDays == rules.Finance.BankruptcyNegativeDays &&
              waiting.CityId == "ostheim" && waiting.Day < 720, "idle bankruptcy not preserved");
        var funded = Run(rules with { Player = rules.Player with { StartingCash = 1_000_000m } });
        Check(funded.Day == 720 && funded.CityId == "ostheim" && !funded.Bankrupt, "live save replay ended early");
        Console.WriteLine("PASS R1 live replay: moving player + rival, default bankruptcy and funded 30/360/720");
    }
}
