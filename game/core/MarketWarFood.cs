using System.Numerics;
using System.Text.Json.Serialization;

namespace Muyeok.Core;

public sealed record RealmFoodSave([property: JsonRequired] string Realm, [property: JsonRequired] long Units);

public sealed partial class Market
{
    // Separate from the city food gauge: crossing a population tier spends only the latter.
    private readonly Dictionary<string, long> _realmFood = new();
    // Leave room for one full int-sized delivery before clamping to the save limit.
    private const long MaxRealmFood = long.MaxValue - int.MaxValue;
    public long RealmFood(string realm) => _realmFood.GetValueOrDefault(realm);

    // Only the two common multipliers are constant. Populations can change even within a day.
    private WarFoodRatio? _fullScale, _rumorScale;
    private WarFoodRatio ThresholdScale(bool rumor)
    {
        var rules = _balance.WarCycle!;
        var perDecade = _balance.Population.NeedPerGroup.PerDecade;
        if (rumor) return _rumorScale ??= WarFoodRatio.Scale(perDecade, rules.GaugeThresholdDays, rules.RumorFillRatio);
        return _fullScale ??= WarFoodRatio.Scale(perDecade, rules.GaugeThresholdDays, 1);
    }

    private WarFoodRatio RealmFoodProduct(string realm)
    {
        var group = FoodGroup;
        BigInteger numerator = 1, denominator = 1;
        foreach (var city in _orderedCities)
        {
            if (_balance.Cities[city].Realm != realm) continue;
            int pop = Population(city);
            // Match PopulationRules.Needs' first open tier and BuildCity's integer opening population.
            foreach (var tier in _balance.Population.NeedTiers)
            {
                if (pop < tier.Pop || !tier.Needs.TryGetValue(group, out var opensAt)) continue;
                numerator *= 10L * pop;
                denominator *= (int)opensAt;
                break;
            }
        }
        return new(numerator, denominator);
    }

    public double RealmThreshold(string realm)
    {
        var days = _balance.WarCycle?.GaugeThresholdDays ?? 0;
        var perDecade = _balance.Population.NeedPerGroup.PerDecade;
        if (days <= 0 || perDecade <= 0) return 0;
        return RealmFoodProduct(realm).DisplayThreshold(ThresholdScale(false), perDecade, days);
    }

    private bool Peaceful(string realm) => !_warPairs.Values.Any(w => w.A == realm || w.B == realm);

    // T and PerDecade are common. Cross-multiply units/log(product) without dividing either side.
    private readonly record struct FoodFill(long Units, WarFoodRatio Product) : IComparable<FoodFill>
    {
        public int CompareTo(FoodFill other) => WarFoodRatio.CompareLogs(other.Product, Units, Product, other.Units);
        internal static FoodFill Lower(FoodFill a, FoodFill b) => a.CompareTo(b) <= 0 ? a : b;
    }

    private FoodFill? ReadyFood(string realm, bool rumor)
    {
        var units = RealmFood(realm);
        var rules = _balance.WarCycle!;
        if (units == 0 || !Peaceful(realm) || rules.GaugeThresholdDays <= 0 ||
            (rumor && rules.RumorFillRatio <= 0) || _balance.Population.NeedPerGroup.PerDecade <= 0) return null;
        var product = RealmFoodProduct(realm);
        return product.HasDemand && product.Reached(units, ThresholdScale(rumor)) ? new FoodFill(units, product) : null;
    }

    public bool RallyRumor(string realm) =>
        _balance.WarCycle is { Auto: true } && ReadyFood(realm, rumor: true) != null;

    // Availability follows current demand and phase. Heard topics are saved separately by each inn visitor.
    internal RealmFoodSave[]? ExportRealmFood() => _realmFood.Count == 0 ? null : _realmFood
        .OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new RealmFoodSave(k.Key, k.Value)).ToArray();

    internal void RestoreRealmFood(RealmFoodSave[]? saved)
    {
        if (saved is { Length: 0 }) throw new InvalidDataException("Empty realm food list");
        foreach (var row in saved ?? [])
        {
            if (row is not { Realm: not null, Units: > 0 and <= MaxRealmFood } ||
                !_realms.Contains(row.Realm) ||
                _balance.WarCycle is not { GaugeThresholdDays: > 0 } ||
                _warPairs.Values.Any(w => w.Phase == WarPhase.Postwar && (w.A == row.Realm || w.B == row.Realm)) ||
                !_realmFood.TryAdd(row.Realm, row.Units))
                throw new InvalidDataException("Invalid realm food gauge");
        }
        // W1 manual pairs had no events. W2 puts one matching clock in each participating realm.
        var tension = _active.Where(p => p.Key.Event == "tension").ToDictionary(p => p.Key.Realm, p => p.Value);
        foreach (var war in _warPairs.Values.Where(w => w.HasTensionEvents))
        {
            if (!tension.Remove(war.A, out var left) || !tension.Remove(war.B, out var right) ||
                left != right || left != new ActiveEvent(war.DaysLeft, _balance.WarCycle!.TensionDays))
                throw new InvalidDataException("Inconsistent national tension clocks");
        }
        if (tension.Count > 0 || _pending.Keys.Any(k => k.Event == "tension"))
            throw new InvalidDataException("Tension event outside its war phase");
    }

    private void StartReadyWars()
    {
        var full = new Dictionary<string, FoodFill>();
        foreach (var realm in _realms)
            if (ReadyFood(realm, rumor: false) is { } fill) full.Add(realm, fill);
        if (full.Count < 2) return;

        // Snapshot the ranking, not eligibility: the first match takes both realms out of peace.
        var pairs = _builtRoads.Select(r => RealmPair(r.A, r.B)).Distinct()
            .Where(p => p.A != p.B && full.ContainsKey(p.A) && full.ContainsKey(p.B))
            .OrderByDescending(p => FoodFill.Lower(full[p.A], full[p.B]))
            .ThenBy(p => p.A, StringComparer.Ordinal).ThenBy(p => p.B, StringComparer.Ordinal);
        foreach (var (a, b) in pairs)
            TryStartTension(a, b);
    }
}
