namespace Muyeok.Core;

// Stable identifiers. Only the first two tiers have rules in EXP2.
public static class RoadTier
{
    public const string None = "none", Dirt = "dirt", Gravel = "gravel", Paved = "paved", Imperial = "imperial";
}

// One entry per shared border. Both directions share the same tier.
public sealed record RoadLink(string A, string B, string Tier);

internal static class RoadNetwork
{
    private static (string, string) Pair(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
    private static bool Positive(double n) => double.IsFinite(n) && n > 0;

    // routes_km is the physical road survey, still used independently by terrain, wars and NPC supply.
    // travel.links covers all borders, including unbuilt crossings with no surveyed road length.
    internal static Route[] Build(Balance rules)
    {
        if (rules.Travel is not { Links: { } links, Dirt: { } dirt, Offroad: { } none } ||
            !Positive(dirt.SpeedMult) || !Positive(none.SpeedMult) || !Positive(none.DistanceMult))
            throw new InvalidDataException("Missing link data or invalid road speed/distance multiplier");
        var roads = new Dictionary<(string, string), Route>();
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
                if (link.Tier != RoadTier.Dirt || a != road.A)
                    throw new InvalidDataException($"Expected a dirt road in survey order: {a}–{b}");
                result.Add(road);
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

    // No promotion in this version. A save must describe the same complete, immutable network.
    internal static void ValidateSave(Balance rules, RoadLink[]? saved)
    {
        var links = rules.Travel.Links;
        if (links is null && saved is null) return;
        if (links is null || saved is null || links.Length != saved.Length || !links.ToHashSet().SetEquals(saved))
            throw new InvalidDataException("Missing, duplicate or incompatible saved road tiers");
    }
}
