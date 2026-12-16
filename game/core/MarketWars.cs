using System.Text.Json.Serialization;

namespace Muyeok.Core;

public sealed record WarCycleRules(int TensionDays, int WarDays, int PostwarDays, bool Auto,
    string[][]? InitialAlliances = null, double GaugeThresholdDays = 0, double RumorFillRatio = 0,
    EventEffect[]? TensionEffects = null, decimal NpcGaugeShare = 0, decimal EmpireOffenseDebuff = 1);
public enum WarPhase { Peace, Tension, War, Postwar }
// A/B are an unordered lookup key. Only a new automatic start has a known direction.
public sealed record WarOpening([property: JsonRequired] string Attacker, [property: JsonRequired] string Defender,
    [property: JsonRequired] double AttackerFill, [property: JsonRequired] double DefenderFill,
    [property: JsonRequired] string Kind);

public sealed record WarRecord(string A, string B, WarPhase Phase, int DaysLeft, IReadOnlyList<string> FrontCities)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarOpening? Opening { get; init; }

    // W1 manual fronts have no national clocks, even if the save is later opened with auto enabled.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HasTensionEvents { get; init; }
}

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

    private (string A, string B) RealmPair(string a, string b) => Pair(_balance.Cities[a].Realm, _balance.Cities[b].Realm);

    // Draft: both ends of every direct cross-border road, not all cities in the two realms.
    private string[] FrontCities((string A, string B) pair, IEnumerable<(string A, string B)>? roads = null) =>
        (roads ?? _builtRoads).Where(r => RealmPair(r.A, r.B) == pair)
        .SelectMany(r => new[] { r.A, r.B }).Distinct().Order(StringComparer.Ordinal).ToArray();

    private void RefreshWarRoads()
    {
        HashSet<string>? changed = null;
        foreach (var (pair, war) in _warPairs)
        {
            var cities = FrontCities(pair);
            if (cities.SequenceEqual(war.FrontCities)) continue;
            _warPairs[pair] = war with { FrontCities = Array.AsReadOnly(cities) };
            (changed ??= new()).UnionWith(war.FrontCities);
            changed.UnionWith(cities);
        }
        if (changed != null) RefreshFronts(changed);
    }

    /// <summary>Daily check or W1 debug start. One undirected record per pair, including during rebuilding.</summary>
    public bool TryStartTension(string a, string b) => TryStartTension(a, b, null);

    private bool TryStartTension(string a, string b, WarOpening? opening)
    {
        var pair = Pair(a, b);
        if (_balance.WarCycle is not { } rules || a == b || _warPairs.ContainsKey(pair)) return false;
        if (rules.Auto && (!Peaceful(a) || !Peaceful(b) || AlliesOf(a).Contains(b))) return false;
        var cities = FrontCities(pair);
        if (cities.Length == 0) return false;
        var hasEvents = rules.Auto && EventData != null;
        _warPairs.Add(pair, new WarRecord(pair.A, pair.B, WarPhase.Tension, rules.TensionDays, Array.AsReadOnly(cities))
            { HasTensionEvents = hasEvents, Opening = opening });
        RefreshFronts(cities);
        if (hasEvents)
        {
            Begin(pair.A, "tension", rules.TensionDays);
            Begin(pair.B, "tension", rules.TensionDays);
            UpdateEventMults();
        }
        return true;
    }

    internal WarRecord[]? ExportWars() => _warPairs.Count == 0 ? null : _warPairs.Values
        .OrderBy(w => w.A, StringComparer.Ordinal).ThenBy(w => w.B, StringComparer.Ordinal).ToArray();

    private bool ValidFronts(WarRecord war, string[] cities, bool legacySurvey)
    {
        if (war.FrontCities is null) return false;
        var pair = (war.A, war.B);
        // Debug can close the last link mid-cycle, but the realms must still share a border.
        if (cities.SequenceEqual(war.FrontCities))
            return cities.Length > 0 || _balance.Travel.Tiered && Roads.Routes.Any(r => RealmPair(r.A, r.B) == pair);
        // R1 v4 saved the exact survey front even after a tier edit. Restore today's front instead.
        return legacySurvey && _balance.Travel.Tiered && war.FrontCities.Count > 0 &&
            FrontCities(pair, _balance.Routes.Select(r => (r.A, r.B))).SequenceEqual(war.FrontCities);
    }

    // A newly loaded shared market already has its events and RNG. Do not start or roll events again.
    internal void ImportWars(WarRecord[]? saved, Dictionary<string, double> stock, bool legacySurvey)
    {
        // The no-war early return is safe for historical fixtures only. In the expanding world,
        // population rebuilds can reorder listings even in peace, changing RNG draws and NPC totals.
        if (saved is null && _lastWarDay.Count == 0 && Roads.Progress == null) return;
        // Only Opening identifies an automatic pair unambiguously; W1 allows multiple manual fronts.
        var automaticRealms = new HashSet<string>(StringComparer.Ordinal);
        foreach (var w in saved ?? Array.Empty<WarRecord>())
        {
            if (w is null || _balance.WarCycle is null || string.CompareOrdinal(w.A, w.B) >= 0 || w.DaysLeft <= 0
                || w.Phase is not (WarPhase.Tension or WarPhase.War or WarPhase.Postwar)
                || w.HasTensionEvents && (w.Phase != WarPhase.Tension || w.DaysLeft > _balance.WarCycle.TensionDays))
                throw new InvalidDataException("Invalid war record");
            var pair = (w.A, w.B);
            if (w.Opening is { } start)
            {
                if (Pair(start.Attacker, start.Defender) != pair || start.Kind != "attack" ||
                    !double.IsFinite(start.AttackerFill) || !double.IsFinite(start.DefenderFill) ||
                    start.AttackerFill < 1 || start.DefenderFill < 0)
                    throw new InvalidDataException("Invalid war opening");
                if (w.Phase == WarPhase.Tension && !w.HasTensionEvents)
                    throw new InvalidDataException("Missing automatic tension events");
                if (!automaticRealms.Add(w.A) || !automaticRealms.Add(w.B))
                    throw new InvalidDataException("Realm in multiple automatic wars");
            }
            var cities = FrontCities(pair);
            if (!ValidFronts(w, cities, legacySurvey)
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
                    _warPairs[pair] = war with { Phase = WarPhase.War, DaysLeft = rules.WarDays, HasTensionEvents = false };
                    break;
                case WarPhase.War:
                    // W2: a draw, no territory changes. Spend both gauges now, not at the end of rebuilding.
                    _realmFood.Remove(war.A);
                    _realmFood.Remove(war.B);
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
