namespace Muyeok.Core;

public sealed record RoadProgressRules(int OpenPassages, int CheckDays, double Gravel, double Paved, double Imperial,
    double OrdinaryPoints, double MaterialPoints, double NpcPoints, string[] Materials, double? RumorFraction = null);

internal sealed record RoadUpgrade(int Day, string A, string B, string Tier);
public sealed record RoadTraffic(string A, string B, int Count);
public sealed record RoadProgressSave(Dictionary<string, double> Gauges, RoadTraffic[] Traffic);

/// <summary>Per-market hidden logistics. Only unbuilt links need passage counters.</summary>
internal sealed class RoadProgress
{
    private readonly RoadProgressRules _rules;
    private readonly WorldRoads _roads;
    private readonly Dictionary<string, double> _gauges;
    private readonly int[] _passages;
    private readonly int[] _openedDay;

    internal RoadProgress(WorldRoads roads, Balance balance, RoadProgressRules rules)
    {
        _rules = rules;
        _roads = roads;
        _passages = new int[roads.Routes.Count];
        _openedDay = new int[roads.Routes.Count];
        _gauges = balance.Cities.Keys.ToDictionary(c => c, _ => 0d);
    }

    internal void Import(string city, double units) => _gauges[city] += units * _rules.NpcPoints;

    internal void Sale(string city, string good, int count) =>
        _gauges[city] += count * (_rules.Materials.Contains(good) ? _rules.MaterialPoints : _rules.OrdinaryPoints);

    internal double Gauge(string city) => _gauges[city];
    internal int Passages(string a, string b) => _passages[_roads.Index(a, b)];

    internal void Cross(string a, string b, int day)
    {
        var i = _roads.Index(a, b);
        var road = _roads.Routes[i];
        if (!road.Offroad || ++_passages[i] < _rules.OpenPassages) return;
        _openedDay[i] = day;
        _roads.Promote(road, day);
    }

    private double Threshold(string tier) => tier switch
    {
        RoadTier.Dirt => _rules.Gravel,
        RoadTier.Gravel => _rules.Paved,
        RoadTier.Paved => _rules.Imperial,
        _ => double.PositiveInfinity
    };

    // Never export a counter to the inn. An unbuilt border has its own threshold, not the towns' gauges.
    internal IEnumerable<Rumor> Hints(string city)
    {
        if (_rules.RumorFraction is not { } fraction) yield break;
        foreach (var road in _roads.Routes)
        {
            if (road.A != city && road.B != city) continue;
            if (RoadTier.Step(road.Tier, 1) is not { } next) continue;
            var near = road.Offroad
                ? Passages(road.A, road.B) > _rules.OpenPassages * fraction
                : Gauge(road.A) + Gauge(road.B) > Threshold(road.Tier) * fraction;
            if (near) yield return new Rumor("road", road.A == city ? road.B : road.A, next, 0, 0);
        }
    }

    // Only the world owner checks, once per scheduled day. The day tick is atomic: an
    // opening by a rival at that same boundary cannot also promote to gravel here.
    internal void CheckDay(int day)
    {
        if (day % _rules.CheckDays != 0) return;
        for (int i = 0; i < _roads.Routes.Count; i++)
        {
            var road = _roads.Routes[i];
            if (_openedDay[i] != day && Gauge(road.A) + Gauge(road.B) > Threshold(road.Tier))
                _roads.Promote(road, day);
        }
    }

    internal void ClearPassages(int i) => _passages[i] = 0;

    internal RoadProgressSave Export() => new(new(_gauges), _roads.Routes
        .Where(r => Passages(r.A, r.B) > 0).Select(r => new RoadTraffic(r.A, r.B, Passages(r.A, r.B))).ToArray());

    internal void Restore(RoadProgressSave saved)
    {
        if (saved.Gauges is null || saved.Traffic is null || saved.Gauges.Count != _gauges.Count)
            throw new InvalidDataException("Incomplete road progress");
        foreach (var (city, value) in saved.Gauges)
        {
            if (!_gauges.ContainsKey(city) || !double.IsFinite(value) || value < 0)
                throw new InvalidDataException("Invalid city logistics");
            _gauges[city] = value;
        }
        foreach (var t in saved.Traffic)
        {
            if (t == null || t.Count <= 0 || t.Count >= _rules.OpenPassages ||
                !_roads.Routes.Any(r => r.Offroad && r.A == t.A && r.B == t.B) || Passages(t.A, t.B) != 0)
                throw new InvalidDataException("Invalid unbuilt crossing count");
            _passages[_roads.Index(t.A, t.B)] = t.Count;
        }
    }
}
