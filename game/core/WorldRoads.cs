namespace Muyeok.Core;

/// <summary>One mutable network per market. Never edit Balance's shared survey or its cached start map.</summary>
internal sealed class WorldRoads
{
    private readonly TravelRules _travel;
    private readonly Route[] _roads;
    private readonly Dictionary<(string, string), int> _indices = new();
    internal IReadOnlyList<Route> Routes { get; }
    internal int Revision { get; private set; }
    internal event Action? Changed;
    internal RoadProgress? Progress { get; }
    internal event Action<RoadUpgrade>? Upgraded;
    internal int Index(string a, string b) => _indices[(a, b)];

    internal void Promote(Route road, int day)
    {
        if (Step(road.A, road.B, 1))
            Upgraded?.Invoke(new RoadUpgrade(day, road.A, road.B, _roads[Index(road.A, road.B)].Tier));
    }

    internal WorldRoads(Balance rules)
    {
        _travel = rules.Travel;
        _roads = (Route[])rules.TravelRoutes.Clone();
        Routes = Array.AsReadOnly(_roads);
        if (!_travel.Tiered) return;
        for (var i = 0; i < _roads.Length; i++)
        {
            var road = _roads[i];
            _indices.Add((road.A, road.B), i);
            _indices.Add((road.B, road.A), i);
        }
        if (_travel.Progression is { } p) Progress = new RoadProgress(this, rules, p);
    }

    internal bool Step(string a, string b, int step)
    {
        if (!_indices.TryGetValue((a, b), out var i) || RoadTier.Step(_roads[i].Tier, step) is not { } tier) return false;
        Progress?.ClearPassages(i);
        _roads[i] = _roads[i] with { Tier = tier };
        Revision++;
        Changed?.Invoke();
        return true;
    }

    internal RoadLink[]? Export() => _travel.Links is null ? null :
        _roads.Select(r => new RoadLink(r.A, r.B, r.Tier)).ToArray();

    // Restore in survey order, regardless of row order in the save. The orientation of each row is fixed.
    internal void Restore(RoadLink[]? saved)
    {
        var links = _travel.Links;
        if (links is null && saved is null) return;
        if (links is null || saved is null || links.Length != saved.Length)
            throw new InvalidDataException("Incomplete saved road network");
        var tiers = new Dictionary<(string, string), string>();
        foreach (var link in saved)
            if (link is null || !RoadTier.Known(link.Tier) || !tiers.TryAdd((link.A, link.B), link.Tier))
                throw new InvalidDataException("Duplicate or unknown saved road tier");
        var changed = false;
        for (var i = 0; i < _roads.Length; i++)
        {
            var road = _roads[i];
            if (!tiers.TryGetValue((road.A, road.B), out var tier) || !_travel.Tiered && tier != road.Tier)
                throw new InvalidDataException($"Incompatible saved road: {road.A}–{road.B}");
            if (tier == road.Tier) continue;
            _roads[i] = road with { Tier = tier };
            changed = true;
        }
        if (!changed) return;
        Revision++;
        Changed?.Invoke();
    }
}
