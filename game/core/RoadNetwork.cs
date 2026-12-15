namespace Muyeok.Core;

// Stable identifiers in both data files and v4 saves.
public static class RoadTier
{
    public const string None = "none", Dirt = "dirt", Gravel = "gravel", Paved = "paved", Imperial = "imperial";
    private static readonly string[] Order = [None, Dirt, Gravel, Paved, Imperial];
    internal static bool Known(string tier) => Array.IndexOf(Order, tier) >= 0;
    internal static string? Step(string tier, int step)
    {
        var i = Array.IndexOf(Order, tier);
        return i >= 0 && step is -1 or 1 && (uint)(i + step) < Order.Length ? Order[i + step] : null;
    }
}

// One entry per shared border. Both directions share the same tier.
public sealed record RoadLink(string A, string B, string Tier);

internal static class RoadNetwork
{
    private static (string, string) Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
    private static bool Positive(double n) => double.IsFinite(n) && n > 0;

    // routes_km is the physical road survey. The live road graph determines current connectivity.
    // travel.links covers all borders, including unbuilt crossings with no surveyed road length.
    internal static Route[] Build(Balance rules)
    {
        if (rules.Travel is not { Links: { } links, Dirt: { } dirt, Offroad: { } none } ||
            !Positive(dirt.SpeedMult) || !Positive(none.SpeedMult) || !Positive(none.DistanceMult))
            throw new InvalidDataException("Missing link data or invalid road speed/distance multiplier");
        var roads = new Dictionary<(string, string), Route>();
        if (rules.Travel.Tiered && (!Positive(rules.Travel.Gravel?.SpeedMult ?? 0) ||
            !Positive(rules.Travel.Paved?.SpeedMult ?? 0) || !Positive(rules.Travel.Imperial?.SpeedMult ?? 0)))
            throw new InvalidDataException("Missing or invalid upper-tier speeds");
        if (rules.Travel.Progression is { } p && (!rules.Travel.Tiered || p.OpenPassages <= 0 || p.CheckDays <= 0 ||
            !Positive(p.Gravel) || !Positive(p.Paved) || !Positive(p.Imperial) || p.Gravel >= p.Paved || p.Paved >= p.Imperial ||
            !Positive(p.OrdinaryPoints) || !Positive(p.MaterialPoints) || !double.IsFinite(p.NpcPoints) || p.NpcPoints < 0 ||
            p.RumorFraction is { } f && (!Positive(f) || f >= 1) ||
            p.Materials is not { Length: > 0 } || p.Materials.Distinct().Count() != p.Materials.Length ||
            p.Materials.Any(id => id == null || !rules.Goods.ContainsKey(id))))
            throw new InvalidDataException("Invalid road progression rules");
        foreach (var road in rules.Routes)
            if (!Positive(road.Km) || road.Tier != RoadTier.Dirt || !roads.TryAdd(Pair(road.A, road.B), road))
                throw new InvalidDataException($"Invalid or duplicate built road: {road.A}–{road.B}");
        var seen = new HashSet<(string, string)>();
        var result = new List<Route>(links.Length);
        foreach (var link in links)
        {
            if (link is not { A: string a, B: string b } || a == b || !rules.Cities.ContainsKey(a) ||
                !rules.Cities.ContainsKey(b) || !seen.Add(Pair(a, b)))
                throw new InvalidDataException($"Invalid or duplicate link: {link}");
            if (roads.Remove(Pair(a, b), out var road))
            {
                if (a != road.A || link.Tier == RoadTier.None || !RoadTier.Known(link.Tier) ||
                    !rules.Travel.Tiered && link.Tier != RoadTier.Dirt)
                    throw new InvalidDataException($"Expected a built road in survey order: {a}–{b}");
                result.Add(road with { Tier = link.Tier });
                continue;
            }
            if (link.Tier != RoadTier.None || rules.Map?.Cities is not { } positions ||
                positions.GetValueOrDefault(a) is not [var x, var z] || positions.GetValueOrDefault(b) is not [var u, var v])
                throw new InvalidDataException($"Expected an unbuilt border with map coordinates: {a}–{b}");
            var km = double.Hypot(x - u, z - v) * none.DistanceMult;
            if (!Positive(km)) throw new InvalidDataException($"Invalid border length: {a}–{b}");
            result.Add(new Route(a, b, km, link.Tier));
        }
        if (roads.Count != 0) throw new InvalidDataException("Missing tier for a built road");
        return result.ToArray();
    }
}
