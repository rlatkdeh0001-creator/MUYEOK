using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    public static void ProgressReplay(Balance live, Balance r1, Balance legacy)
    {
        Check(r1.Travel.Progression == null && r1.TravelRoutes.SequenceEqual(live.TravelRoutes), "R1 reference");
        var prior = new Simulation(r1, "mittelfeld", 2026);
        var start = new Simulation(live, "mittelfeld", 2026);
        var startData = JsonNode.Parse(start.Save())!.AsObject();
        Check(startData.Remove("RoadProgress") && startData.ToJsonString() == JsonNode.Parse(prior.Save())!.ToJsonString(),
            "R2 changed initial warmup, stock order or RNG");
        Check(prior.BeginDirectTravel("ostheim"), "R1 crossing missing");
        prior.CatchUp(3.25);
        var old = prior.Save();
        var migrated = Simulation.Load(live, old);
        Check(!old.Contains("RoadProgress") && !new Simulation(legacy,"tiel").Save().Contains("RoadProgress") &&
            migrated.WorldRoutes.SequenceEqual(prior.WorldRoutes) && migrated.Spot == prior.Spot &&
            live.Cities.Keys.All(c => migrated.Market.Roads.Progress!.Gauge(c) == 0), "pre-R2 v4 upgrade");
        migrated.CatchUp(50);
        Check(migrated.Market.Roads.Progress!.Passages("ostheim","mittelfeld") == 1, "v4 incoming trip lost");
        RoundTrip(migrated);
        void Corrupt(Action<JsonNode> edit)
        {
            var save = JsonNode.Parse(migrated.Save())!;
            edit(save);
            Reject(() => Simulation.Load(live,save.ToJsonString()), "corrupt progress");
        }
        Corrupt(n => n["RoadProgress"]!["Gauges"]!["tiel"] = -1);
        Corrupt(n => n["RoadProgress"]!["Gauges"]!.AsObject().Remove("tiel"));
        Corrupt(n => n["RoadProgress"]!["Traffic"]![0]!["Count"] = 30);
        Corrupt(n => n["RoadProgress"]!["Traffic"]![0]!["B"] = "unknown");
        Corrupt(n => n["RoadProgress"]!["Traffic"]!.AsArray().Add(n["RoadProgress"]!["Traffic"]![0]!.DeepClone()));
        Corrupt(n => n["Rivals"]![0]!["State"]!["RoadProgress"] = n["RoadProgress"]!.DeepClone());
        Console.WriteLine("PASS R2 pre-R2 v4 in transit, v3 opt-out, shared progress only at root and malformed saves rejected");

        foreach (bool funded in new[] {false, true})
        {
            var sim = new Simulation(live, "mittelfeld", 2026);
            if (funded) sim.DebugSetCash(1_000_000m);
            Check(sim.BeginDirectTravel("ostheim"), "R2 crossing missing");
            sim.CatchUp(3.25);
            var saved = sim.Save();
            CheckNetwork(sim, saved);
            var rival = JsonNode.Parse(saved)!["Rivals"]![0]!["State"]!;
            Check(rival["RoadProgress"] == null && rival["Legs"] is JsonArray { Count: > 0 } legs && legs.All(l =>
                Edge(sim, (string)l!["A"]!, (string)l["B"]!).Tier == (string)l["Tier"]!), "R2 moving rival tiers");
            var copy = RoundTrip(sim);
            var initial = live.TravelRoutes.ToDictionary(r => (r.A,r.B));
            var changes = new List<RoadUpgrade>();
            var replay = new List<RoadUpgrade>();
            sim.Market.Roads.Upgraded += changes.Add;
            copy.Market.Roads.Upgraded += replay.Add;
            foreach (double span in new[] {26.75,330,360})
            {
                int first = changes.Count;
                sim.CatchUp(span);
                copy.CatchUp(span);
                Check(copy.Save() == sim.Save() && changes.SequenceEqual(replay), $"R2 replay diverged on {sim.Day}");
                foreach (var e in changes.Skip(first))
                {
                    var r = initial[(e.A,e.B)];
                    Check(e.Day <= sim.Day && e.Tier == Tiers[Array.IndexOf(Tiers,r.Tier) + 1] &&
                        (r.Offroad || e.Day % 30 == 0), "undeclared change");
                    initial[(e.A,e.B)] = r with { Tier = e.Tier };
                }
                Check(sim.WorldRoutes.ToHashSet().SetEquals(initial.Values), "unexpected or missing tier change");
                copy = RoundTrip(copy);
                copy.Market.Roads.Upgraded += replay.Add;
                RoundTrip(sim);
            }
            Check(sim.CityId == "ostheim" && (funded ? sim.Day == 720 && !sim.Bankrupt && changes.Count > 0 :
                sim.Bankrupt && sim.NegativeDays == live.Finance.BankruptcyNegativeDays && sim.Day < 720), "R2 replay horizon");
            Console.WriteLine($"PASS R2 30/360/720 active rival replay: funded={funded} day={sim.Day} bankrupt={sim.Bankrupt} changes={changes.Count} first={changes.FirstOrDefault()}");
        }
    }
}
