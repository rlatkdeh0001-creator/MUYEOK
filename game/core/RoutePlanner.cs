namespace Muyeok.Core;

public sealed record Journey(IReadOnlyList<Route> Legs)
{
    public int TotalDays => Legs.Sum(leg => leg.Days);
    public string Destination => Legs[^1].B;
}

public sealed record TravelLeg(Route Road, double StartOffset = 0)
{
    public string A => Road.A;
    public string B => Road.B;
    public double Days => Road.Days - StartOffset;
    public double StartFraction => StartOffset / Road.Days;
}

public sealed record TravelPlan(IReadOnlyList<TravelLeg> Legs)
{
    public double TotalDays { get; } = Legs.Sum(leg => leg.Days);
    public string Destination => Legs[^1].B;
}

internal sealed class RoutePlanner
{
    private readonly Dictionary<string, List<Route>> _outgoing;
    private readonly Dictionary<string, Dictionary<string, Journey>> _cache = new();

    public RoutePlanner(Balance rules)
    {
        _outgoing = rules.Cities.Keys.ToDictionary(id => id, _ => new List<Route>());
        foreach (var route in rules.Routes)
        {
            if (route.Days <= 0) throw new InvalidDataException("Route duration must be positive");
            _outgoing[route.A].Add(route);
            _outgoing[route.B].Add(new Route(route.B, route.A, route.Days));
        }
    }

    public IEnumerable<Route> Direct(string origin) => _outgoing[origin];

    public Journey? Find(string origin, string destination)
    {
        if (origin == destination || !_outgoing.ContainsKey(destination)) return null;
        if (!_cache.TryGetValue(origin, out var results))
            _cache[origin] = results = BuildRoutes(origin);
        return results.GetValueOrDefault(destination);
    }

    private Dictionary<string, Journey> BuildRoutes(string origin)
    {
        var previous = new Dictionary<string, Route>();
        var distance = new Dictionary<string, int> { [origin] = 0 };
        var queue = new PriorityQueue<string, (int Days, int Order)>();
        var order = 0;
        queue.Enqueue(origin, (0, order++));
        while (queue.TryDequeue(out var city, out var priority))
        {
            if (priority.Days != distance[city]) continue;
            foreach (var road in _outgoing[city])
            {
                var days = checked(priority.Days + road.Days);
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
