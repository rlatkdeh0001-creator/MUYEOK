namespace Muyeok.Core;

public sealed record Journey(IReadOnlyList<Route> Legs)
{
    public double TotalKm { get; } = Legs.Sum(leg => leg.Km);
    public string Destination => Legs[^1].B;
}

public sealed record TravelLeg(Route Road, double StartOffset = 0, bool Returning = false, bool DirectionUnknown = false)
{
    internal bool CountsPassage => Road.Offroad && !Returning && !DirectionUnknown;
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
    private readonly Simulation _caravan;
    private readonly string[] _realmSamples;
    private readonly double[] _realmSpeeds;
    private bool _hasWagon;
    private double _desertBonus;
    private int _revision;
    private readonly Dictionary<(string, string), (bool Mountain, bool Desert, string Risk)> _terrain = new();
    private readonly Dictionary<string, List<Route>> _outgoing;
    private readonly Dictionary<(string, bool), Dictionary<string, Journey>> _cache = new();
    private readonly Dictionary<string, Dictionary<string, double>> _distances = new();

    public RoutePlanner(Simulation caravan)
    {
        _caravan = caravan;
        var rules = _rules = caravan.Rules;
        _realmSamples = rules.Travel.Offroad is null ? [] : rules.Cities.Keys.DistinctBy(c => rules.Cities[c].Realm).ToArray();
        _realmSpeeds = new double[_realmSamples.Length];
        _outgoing = rules.Cities.Keys.ToDictionary(id => id, _ => new List<Route>());
        ReloadRoads();
    }

    internal void ReloadRoads()
    {
        // A new surface changes time and the rival's destinations, never the shortest physical km.
        _cache.Clear();
        _revision++;
        foreach (var edges in _outgoing.Values) edges.Clear();
        foreach (var route in _caravan.WorldRoutes)
        {
            if (!double.IsFinite(route.Km) || route.Km <= 0) throw new InvalidDataException("Route distance must be positive");
            _outgoing[route.A].Add(route);
            _outgoing[route.B].Add(route.Reverse());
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

    // Only relative edge speeds affect the optimal route. World speed, manual driving and herd
    // size scale all edges together. The same revision also invalidates the rival's destination list.
    public int RefreshCosts()
    {
        if (_rules.Travel.Offroad is null) return 0;
        var wagon = _caravan.Wagons > 0;
        var changed = wagon != _hasWagon || _caravan.DesertBonus != _desertBonus;
        _hasWagon = wagon;
        _desertBonus = _caravan.DesertBonus;
        for (int i = 0; i < _realmSamples.Length; i++)
        {
            var city = _realmSamples[i];
            var speed = _caravan.Market.SpeedMult(city, city);
            if (_realmSpeeds[i] == speed) continue;
            _realmSpeeds[i] = speed;
            changed = true;
        }
        if (changed) { _cache.Clear(); _revision++; }
        return _revision;
    }

    public Journey? Find(string origin, string destination, bool allowMountain = true)
    {
        if (origin == destination || !_outgoing.ContainsKey(origin) || !_outgoing.ContainsKey(destination)) return null;
        RefreshCosts();
        if (!_cache.TryGetValue((origin, allowMountain), out var results))
            _cache[(origin, allowMountain)] = results = BuildRoutes(origin, allowMountain);
        return results.GetValueOrDefault(destination);
    }

    // Merit is based on shortest physical distance, independent of travel speed or detours.
    public double ShortestKm(string origin, string destination)
    {
        if (origin == destination || !_outgoing.ContainsKey(origin)) return 0;
        if (_rules.Travel.Offroad is null) return Find(origin, destination)?.TotalKm ?? 0;
        if (!_distances.TryGetValue(origin, out var distances))
            _distances[origin] = distances = Search(origin, allowMountain: true, byTime: false);
        return distances.GetValueOrDefault(destination);
    }

    private Dictionary<string, double> Search(string origin, bool allowMountain, bool byTime,
        Dictionary<string, Route>? previous = null)
    {
        var costs = new Dictionary<string, double> { [origin] = 0 };
        var queue = new PriorityQueue<string, (double Cost, int Order)>();
        var order = 0;
        queue.Enqueue(origin, (0, order++));
        while (queue.TryDequeue(out var city, out var priority))
        {
            if (priority.Cost != costs[city]) continue;
            foreach (var road in Direct(city, allowMountain))
            {
                var edge = byTime ? road.Km / (_rules.Travel.BaseKmPerDay * _caravan.RoadRate(road)) : road.Km;
                var cost = priority.Cost + edge;
                if (!double.IsFinite(cost)) continue;
                if (costs.TryGetValue(road.B, out var oldCost) && oldCost <= cost) continue;
                costs[road.B] = cost;
                if (previous != null) previous[road.B] = road;
                queue.Enqueue(road.B, (cost, order++));
            }
        }
        return costs;
    }

    private Dictionary<string, Journey> BuildRoutes(string origin, bool allowMountain)
    {
        // Preserve the old km-based routing and input-order tie break for road-only worlds.
        var previous = new Dictionary<string, Route>();
        Search(origin, allowMountain, _rules.Travel.Offroad != null, previous);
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