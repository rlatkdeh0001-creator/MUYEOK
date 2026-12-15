using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Muyeok.Core;

// dotnet run --project tools/spacing/checks/Spacing.Tests.csproj -- . [candidate.json]
// The fixture supplies the original border/tier contract, never the candidate's distances.
internal static partial class Spacing
{
    const string ReferenceSha = "46B6678BBA87035A9928C317A8E53B0371998E91A507B8B51A0DE1794B4296F4";
    static string Digest(string path) => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(File.ReadAllText(path).Replace("\r\n", "\n"))));

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    static void Near(double value, double expected, string message) =>
        Check(Math.Abs(value - expected) < 1e-9, $"{message}: {value:R} != {expected:R}");

    static int Main(string[] args)
    {
        try
        {
            Check(args.Length is 1 or 2, "Usage: Spacing.Tests <repo-root> [candidate.json]");
            var fixture = Path.Combine(args[0], "game", "tests", "fixtures", "road-28.json");
            var path = args.Length == 2 ? args[1] : Path.Combine(args[0], "balance-data", "p0_economy.json");
            Check(Digest(fixture) == ReferenceSha, "road-28.json is not the 733b52c fixture");
            var hash = Digest(path);
            Console.WriteLine($"INPUT {path} SHA256(LF)={hash} control733b52c={hash == ReferenceSha}");
            var original = Balance.Load(fixture);
            var candidate = Balance.Load(path);
            var edges = Survey(original, candidate, path);
            var quiet = candidate with {
                Rivals = [], RivalMeet = null, Encounters = candidate.Encounters with { ChancePerDay = new() },
                Supply = candidate.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 },
                PriceModel = candidate.PriceModel with { Events = null, Noise = null, WarmupDays = 0 }
            };
            var routes = Paths(quiet, edges);
            Movement(quiet, edges, routes);
            Legacy(original, candidate);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"FAIL spacing: {e}");
            return 1;
        }
    }

    sealed record Edge(string A, string B, string Tier, double Km, double Speed)
    {
        public double Days => Km / Speed;
        public void Verify(Route actual)
        {
            Check((actual.A, actual.B, actual.Tier) == (A, B, Tier), $"{A}->{B} expected {Tier}, got {actual}");
            Near(actual.Km, Km, $"{A}->{B} physical km");
        }
    }

    static Dictionary<(string, string), Edge> Survey(Balance original, Balance live, string path)
    {
        Check(live.Cities.Count == 28 && live.Cities.Keys.ToHashSet().SetEquals(original.Cities.Keys), "city IDs");
        var t = original.Travel;
        var actual = live.Travel;
        Check(live.SaveVersion == 4 && actual.BaseKmPerDay == 25 && actual.Offroad == t.Offroad &&
            actual.Dirt == t.Dirt && actual.Gravel == t.Gravel && actual.Paved == t.Paved && actual.Imperial == t.Imperial,
            "v4 or road speed/distance rules changed");
        Check(actual.Links?.Length == 67 && live.TravelRoutes.Length == 67, "expected 67 borders");
        Check(live.IsMountain("weidenfeld", "lamarche"), "western mountain pass lost");

        // Read physical lengths and coordinates independently of Balance.Load / RoadNetwork.Build.
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var positions = json.RootElement.GetProperty("map").GetProperty("cities");
        var built = json.RootElement.GetProperty("routes_km").EnumerateArray().ToDictionary(
            r => (r[0].GetString()!, r[1].GetString()!), r => r[2].GetDouble());
        var links = actual.Links!.ToHashSet();
        var result = new Dictionary<(string, string), Edge>();
        foreach (var link in t.Links!)
        {
            var (a, b, tier) = link;
            Check(links.Remove(link), $"changed or missing starting link: {a}->{b} {tier}");
            double km;
            if (tier == "none")
            {
                var p = positions.GetProperty(a);
                var q = positions.GetProperty(b);
                var dx = p[0].GetDouble() - q[0].GetDouble();
                var dz = p[1].GetDouble() - q[1].GetDouble();
                km = Math.Sqrt(dx * dx + dz * dz) * t.Offroad!.DistanceMult;
            }
            else Check(built.Remove((a, b), out km), $"missing survey {a}->{b}");
            var rate = tier switch {
                "none" => t.Offroad!.SpeedMult, "dirt" => t.Dirt!.SpeedMult, "gravel" => t.Gravel!.SpeedMult,
                _ => throw new InvalidDataException($"unexpected starting tier {tier}")
            };
            var edge = new Edge(a, b, tier, km, t.BaseKmPerDay * rate);
            edge.Verify(live.TravelRoutes.Single(r => r.A == a && r.B == b));
            result.Add((a, b), edge);
            result.Add((b, a), edge with { A = b, B = a });
        }
        Check(links.Count == 0 && built.Count == 0, "extra borders or surveyed roads");
        Console.WriteLine("PASS spacing survey: 67 original pairs and tiers, 36 surveyed, 31 unbuilt distances");
        return result;
    }

    static Dictionary<(string, string), Edge[]> Paths(Balance rules, Dictionary<(string, string), Edge> edges)
    {
        var cities = rules.Cities.Keys;
        // Floyd-Warshall on independent travel costs; do not assume any tie-break order.
        var best = new Dictionary<(string, string), double>();
        foreach (var a in cities)
        foreach (var b in cities)
            best[(a, b)] = a == b ? 0 : edges.GetValueOrDefault((a, b))?.Days ?? double.PositiveInfinity;
        foreach (var k in cities)
        foreach (var a in cities)
        foreach (var b in cities)
            best[(a, b)] = Math.Min(best[(a, b)], best[(a, k)] + best[(k, b)]);

        var paths = new Dictionary<(string, string), Edge[]>();
        var planner = new Simulation(rules, "tiel");
        var rejected = 0;
        foreach (var a in cities)
        {
            var sim = new Simulation(rules, a);
            var before = sim.Save();
            var direct = sim.DirectRoutes().ToDictionary(r => r.B);
            Check(direct.Keys.ToHashSet().SetEquals(edges.Values.Where(e => e.A == a).Select(e => e.B)), $"neighbors {a}");
            foreach (var road in direct.Values) edges[(a, road.B)].Verify(road);
            Check(!sim.BeginDirectTravel(a) && sim.FindRoute(a) is null, $"self trip {a}");
            foreach (var b in cities.Where(b => b != a))
            {
                var key = $"{a}->{b}";
                if (!edges.ContainsKey((a, b)))
                {
                    Check(!sim.BeginDirectTravel(b) && sim.ActiveJourney is null, $"non-border direct departure {key}");
                    rejected++;
                }
                var path = planner.RouteBetween(a, b) ?? throw new InvalidOperationException($"unreachable {key}");
                Check(sim.FindRoute(b)?.Legs.SequenceEqual(path.Legs) == true, $"FindRoute disagrees {key}");
                var visited = new HashSet<string> { a };
                var at = a;
                var legs = new List<Edge>();
                foreach (var road in path.Legs)
                {
                    Check(road.A == at && visited.Add(road.B), $"broken or looping journey {key}");
                    var edge = edges[(road.A, road.B)];
                    edge.Verify(road);
                    legs.Add(edge);
                    at = road.B;
                }
                Check(at == b, $"wrong destination {key}");
                Near(path.TotalKm, legs.Sum(e => e.Km), $"path distance {key}");
                Near(legs.Sum(e => e.Days), best[(a, b)], $"not fastest {key}");
                Near(sim.EstimateDays(path), best[(a, b)], $"wrong ETA {key}");
                paths.Add((a, b), legs.ToArray());
            }
            Check(sim.Save() == before, $"queries or rejected departures changed state at {a}");
        }
        Check(paths.Count == 756 && rejected == 622, "incomplete coverage");
        Console.WriteLine($"PASS spacing paths: {paths.Count} ordered fastest paths, {rejected} non-border direct rejections");
        return paths;
    }
}
