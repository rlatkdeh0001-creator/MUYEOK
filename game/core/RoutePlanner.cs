namespace Muyeok.Core;

public sealed record Journey(IReadOnlyList<Route> Legs)
{
    public int TotalKm { get; } = Legs.Sum(leg => leg.Km);
    public string Destination => Legs[^1].B;
}

public sealed record TravelLeg(Route Road, double StartOffset = 0)
{
    public string A => Road.A;
    public string B => Road.B;
    public double Km => Road.Km - StartOffset;
    public double StartFraction => StartOffset / Road.Km;
}

public sealed record TravelPlan(IReadOnlyList<TravelLeg> Legs)
{
    public double TotalKm { get; } = Legs.Sum(leg => leg.Km);
    public string Destination => Legs[^1].B;
}

internal sealed class RoutePlanner
{
    private readonly Balance _rules;
    private readonly Dictionary<(string, string), (bool Mountain, bool Desert, string Risk)> _terrain = new();
    private readonly Dictionary<string, List<Route>> _outgoing;
    private readonly Dictionary<(string, bool), Dictionary<string, Journey>> _cache = new();

    public RoutePlanner(Balance rules)
    {
        _rules = rules;
        _outgoing = rules.Cities.Keys.ToDictionary(id => id, _ => new List<Route>());
        foreach (var route in rules.Routes)
        {
            if (route.Km <= 0) throw new InvalidDataException("Route distance must be positive");
            _outgoing[route.A].Add(route);
            _outgoing[route.B].Add(new Route(route.B, route.A, route.Km));
        }
    }

    // Per rules instance, including restored legs. Risk can be keyed in either direction.
    public (bool Mountain, bool Desert, string Risk) Terrain(Route road)
    {
        var key = (road.A, road.B);
        if (!_terrain.TryGetValue(key, out var info))
            _terrain[key] = info = (_rules.IsMountain(road.A, road.B), _rules.IsDesert(road.A, road.B),
                _rules.Encounters.Risk(road.A, road.B));
        return info;
    }

    public bool IsMountain(Route road) => Terrain(road).Mountain;

    public IEnumerable<Route> Direct(string origin, bool allowMountain = true) =>
        _outgoing[origin].Where(r => allowMountain || !IsMountain(r));

    public Journey? Find(string origin, string destination, bool allowMountain = true)
    {
        if (origin == destination || !_outgoing.ContainsKey(destination)) return null;
        if (!_cache.TryGetValue((origin, allowMountain), out var results))
            _cache[(origin, allowMountain)] = results = BuildRoutes(origin, allowMountain);
        return results.GetValueOrDefault(destination);
    }

    private Dictionary<string, Journey> BuildRoutes(string origin, bool allowMountain)
    {
        var previous = new Dictionary<string, Route>();
        var distance = new Dictionary<string, int> { [origin] = 0 };
        var queue = new PriorityQueue<string, (int Days, int Order)>();
        var order = 0;
        queue.Enqueue(origin, (0, order++));
        while (queue.TryDequeue(out var city, out var priority))
        {
            if (priority.Days != distance[city]) continue;
            foreach (var road in Direct(city, allowMountain))
            {
                var days = checked(priority.Days + road.Km);
                if (distance.TryGetValue(road.B, out var oldDays) && oldDays <= days) continue;
                distance[road.B] = days;
                previous[road.B] = road;
                queue.Enqueue(road.B, (days, order++));
            }
        }

        var result = new Dictionary<string, Journey>();
        foreach (var destination in previous.Keys)
        {
            var legs = new List<Route>();
            for (var at = destination; at != origin; at = previous[at].A)
                legs.Add(previous[at]);
            legs.Reverse();
            result.Add(destination, new Journey(legs.AsReadOnly()));
        }
        return result;
    }
}
