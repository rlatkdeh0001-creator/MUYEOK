namespace Muyeok.Core;

public sealed record WarCycleRules(int TensionDays, int WarDays, int PostwarDays, bool Auto,
    string[][]? InitialAlliances = null);
public enum WarPhase { Peace, Tension, War, Postwar }
public sealed record WarRecord(string A, string B, WarPhase Phase, int DaysLeft, IReadOnlyList<string> FrontCities);

public sealed partial class Market
{
    private readonly Dictionary<(string A, string B), WarRecord> _warPairs = new();

    private static (string A, string B) Pair(string a, string b) =>
        string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);

    public WarRecord? WarBetween(string a, string b) => _warPairs.GetValueOrDefault(Pair(a, b));
    public WarPhase PhaseBetween(string a, string b) => WarBetween(a, b)?.Phase ?? WarPhase.Peace;
    public string WarStateOf(string city) => _warState.GetValueOrDefault(city, "peace");

    public string[] EnemiesOf(string realm) => _warPairs.Values
        .Where(w => (w.A == realm || w.B == realm) && w.Phase is WarPhase.Tension or WarPhase.War)
        .Select(w => w.A == realm ? w.B : w.A).Order(StringComparer.Ordinal).ToArray();

    // Starting relations only: a realm need not have a city, and allies never join a war here.
    public string[] AlliesOf(string realm) => (_balance.WarCycle?.InitialAlliances ?? [])
        .Where(pair => pair[0] == realm || pair[1] == realm)
        .Select(pair => pair[0] == realm ? pair[1] : pair[0]).Distinct().Order(StringComparer.Ordinal).ToArray();

    // Draft: both ends of every direct cross-border road, not all cities in the two realms.
    private string[] FrontCities((string A, string B) pair) => _balance.Routes
        .Where(r => Pair(_balance.Cities[r.A].Realm, _balance.Cities[r.B].Realm) == pair)
        .SelectMany(r => new[] { r.A, r.B }).Distinct().Order(StringComparer.Ordinal).ToArray();

    /// <summary>Tests/debug only. One undirected record per pair, including during rebuilding.</summary>
    public bool TryStartTension(string a, string b)
    {
        var pair = Pair(a, b);
        if (_balance.WarCycle is not { } rules || a == b || _warPairs.ContainsKey(pair)) return false;
        var cities = FrontCities(pair);
        if (cities.Length == 0) return false;
        _warPairs.Add(pair, new WarRecord(pair.A, pair.B, WarPhase.Tension, rules.TensionDays, Array.AsReadOnly(cities)));
        RefreshFronts(cities);
        return true;
    }

    internal WarRecord[]? ExportWars() => _warPairs.Count == 0 ? null : _warPairs.Values
        .OrderBy(w => w.A, StringComparer.Ordinal).ThenBy(w => w.B, StringComparer.Ordinal).ToArray();

    // A newly loaded shared market already has its events and RNG. Do not start or roll events again.
    internal void ImportWars(WarRecord[]? saved, Dictionary<string, double> stock)
    {
        // The saved national war history survives the last postwar day. Restore its market
        // order as well, without inventing a pair or changing the normal peace-only load path.
        if (saved is null && _lastWarDay.Count == 0) return;
        foreach (var w in saved ?? Array.Empty<WarRecord>())
        {
            if (w is null || _balance.WarCycle is null || string.CompareOrdinal(w.A, w.B) >= 0 || w.DaysLeft <= 0
                || w.Phase is not (WarPhase.Tension or WarPhase.War or WarPhase.Postwar))
                throw new InvalidDataException("Invalid war record");
            var pair = (w.A, w.B);
            var cities = FrontCities(pair);
            if (cities.Length == 0 || w.FrontCities == null || !cities.SequenceEqual(w.FrontCities)
                || !_warPairs.TryAdd(pair, w with { FrontCities = Array.AsReadOnly(cities) }))
                throw new InvalidDataException("Invalid border or duplicate war record");
        }
        RefreshFronts(_warPairs.Values.SelectMany(w => w.FrontCities).Distinct());
        RestoreStockOrder(stock);
    }

    // Rebuilding cities from final population can reorder stockpiles. The daily noise RNG
    // visits them in enumeration order, so loading a war must restore that order, too.
    private void RestoreStockOrder(Dictionary<string, double> stock)
    {
        var order = stock.Keys.Select((key, i) => (key, i)).ToDictionary(p => p.key, p => p.i);
        void Restore(string kind, Dictionary<(string City, string Id), Stockpile> piles)
        {
            var sorted = piles.OrderBy(p => order.GetValueOrDefault($"{kind}|{p.Key.City}|{p.Key.Id}", int.MaxValue)).ToArray();
            piles.Clear();
            foreach (var (key, pile) in sorted) piles.Add(key, pile);
        }
        Restore("P", _producers);
        Restore("N", _pools);
        Restore("S", _side);
        Restore("W", _inputs);
        _dailyPiles = null;
        foreach (var city in _orderedCities)
            _cityPools[city] = _pools.Where(p => p.Key.City == city).Select(p => p.Value).ToArray();
    }

    // Called once per shared market day, after today's flow and before tomorrow's national events.
    private void AdvanceWars()
    {
        if (_warPairs.Count == 0) return;
        var rules = _balance.WarCycle!;
        HashSet<string>? changed = null;
        foreach (var (pair, war) in _warPairs)
        {
            if (war.DaysLeft > 1)
            {
                _warPairs[pair] = war with { DaysLeft = war.DaysLeft - 1 };
                continue;
            }
            (changed ??= new()).UnionWith(war.FrontCities);
            switch (war.Phase)
            {
                case WarPhase.Tension:
                    _warPairs[pair] = war with { Phase = WarPhase.War, DaysLeft = rules.WarDays };
                    break;
                case WarPhase.War:
                    _warPairs[pair] = war with { Phase = WarPhase.Postwar, DaysLeft = rules.PostwarDays };
                    break;
                case WarPhase.Postwar:
                    _warPairs.Remove(pair);
                    break;
            }
        }
        if (changed != null) RefreshFronts(changed);
    }

    // Draft priority for a shared city: war > tension > rebuilding. Leave unrelated manual states alone.
    private void RefreshFronts(IEnumerable<string> cities)
    {
        foreach (var city in cities)
        {
            var state = "peace";
            foreach (var war in _warPairs.Values)
            {
                if (!war.FrontCities.Contains(city)) continue;
                if (war.Phase == WarPhase.War) { state = "war_front"; break; }
                if (war.Phase == WarPhase.Tension) state = "tension";
                else if (state == "peace") state = "postwar";
            }
            SetWarState(city, state);
        }
    }
}
