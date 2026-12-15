using System.Text.Json.Nodes;
using Muyeok.Core;

internal static partial class TierTests
{
    static readonly string[] Tiers = ["none", "dirt", "gravel", "paved", "imperial"];
    static readonly double[] Speeds = [.5, 1, 1.25, 1.5, 2];
    const double Base = 25;

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("R1: " + reason);
    }

    static void Near(double actual, double expected, string reason) =>
        Check(Math.Abs(actual - expected) < 1e-9, $"{reason}: {actual:R} != {expected:R}");

    static void Reject(Action attempt, string reason)
    {
        try { attempt(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("R1: accepted " + reason);
    }

    // Frozen shared edges of the EXP2 district mask, NOT inferred from the input under test.
    // Built edges are covered separately by the routes_km survey. A corner isn't a shared edge.
    static readonly (string A, string B)[] Crossings = [
        ("beaumarche", "lerchenfeld"), ("beaumarche", "tamast"),
        ("bergstadt", "kaltenbrunn"), ("bergstadt", "montroche"), ("bergstadt", "nordheim"),
        ("bergstadt", "torburg"), ("bergstadt", "westheim"), ("frostheim", "kaltenbrunn"),
        ("kaltenbrunn", "nordwald"), ("kaltenbrunn", "schneefeld"), ("kaltenbrunn", "waldheim"),
        ("lerchenfeld", "mittelfeld"), ("lerchenfeld", "tamast"), ("lerchenfeld", "wiesental"),
        ("lindenau", "nordheim"), ("lindenau", "ostheim"), ("marktdorf", "mittelfeld"),
        ("marktdorf", "ostheim"), ("marktdorf", "tamast"), ("mittelfeld", "ostheim"),
        ("mittelfeld", "wiesental"), ("nordheim", "waldheim"), ("nordheim", "westheim"),
        ("nordwald", "waldheim"), ("ostheim", "seeheim"), ("ostheim", "waldheim"),
        ("salzbrueck", "sandburg"), ("seeheim", "waldheim"), ("torburg", "weidenfeld"),
        ("torburg", "wiesental"), ("westheim", "wiesental")
    ];

    public static void Initial(Balance rules, string path)
    {
        var travel = JsonNode.Parse(File.ReadAllText(path))!["travel"]!;
        Check(rules.SaveVersion == 4 && rules.Travel.BaseKmPerDay == Base, "v4 / base km per day");
        for (int i = 0; i < Tiers.Length; ++i)
        {
            var key = i == 0 ? "offroad" : Tiers[i];
            Check(travel[key]?["speed_mult"]?.GetValue<double>() == Speeds[i], $"travel.{key}.speed_mult must be {Speeds[i]}");
        }
        Check(travel["offroad"]!["distance_mult"]!.GetValue<double>() == 1.2, "offroad distance multiplier");
        var west = new HashSet<(string, string)> { ("tiel", "westheim"), ("westheim", "torburg"), ("torburg", "lamarche") };
        var expected = rules.Routes.ToDictionary(r => (r.A, r.B), r => r with { Tier = west.Contains((r.A, r.B)) ? "gravel" : "dirt" });
        Check(expected.Count == 36 && west.IsSubsetOf(expected.Keys), "western corridor or surveyed roads missing");
        foreach (var (a, b) in Crossings)
        {
            var p = rules.Map!.Cities[a];
            var q = rules.Map.Cities[b];
            var dx = p[0] - q[0];
            var dz = p[1] - q[1];
            expected.Add((a, b), new Route(a, b, 1.2 * Math.Sqrt(dx * dx + dz * dz), "none"));
        }
        var links = travel["links"]!.AsArray();
        var graph = rules.TravelRoutes.ToDictionary(r => (r.A, r.B));
        Check(links.Count == 67 && graph.Count == 67 && expected.Count == 67, "border count");
        foreach (var row in links)
        {
            var pair = ((string)row!["a"]!, (string)row["b"]!);
            Check(expected.Remove(pair, out var edge), $"unknown or duplicate {pair}");
            var actual = graph[pair];
            Check((string)row["tier"]! == edge!.Tier && actual.Tier == edge.Tier && actual.Offroad == (edge.Tier == "none"), $"{pair} tier");
            Near(actual.Km, edge.Km, $"{pair} physical km");
        }
        Check(expected.Count == 0, "missing shared edges");
        Console.WriteLine("PASS R1 input: west 3 gravel, 33 dirt, 31 unbuilt borders, five multipliers and fixed km");
    }
}
