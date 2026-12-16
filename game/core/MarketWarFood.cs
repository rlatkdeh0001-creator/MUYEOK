using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Muyeok.Core;

public sealed record RealmFoodSave([property: JsonRequired] string Realm,
    [property: JsonRequired, JsonConverter(typeof(RealmFoodUnitsConverter))] decimal Units);

// Check the original digits before RestoreRealmFood validates the scale and range of the decimal.
internal sealed class RealmFoodUnitsConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var number = JsonElement.ParseValue(ref reader);
        if (number.ValueKind != JsonValueKind.Number || !number.TryGetDecimal(out var units) ||
            !WarFoodRatio.MatchesDecimal(number.GetRawText(), units))
            throw new JsonException("Inexact realm food gauge");
        return units;
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options) =>
        writer.WriteNumberValue(value);
}

public sealed partial class Market
{
    // Separate from the city food gauge: crossing a population tier spends only the latter.
    private readonly Dictionary<string, decimal> _realmFood = new();
    private readonly Dictionary<string, NpcTotal> _npcFood = new();
    internal event Action<string, NpcTotal, decimal>? NpcFoodDelivered;
    // Preserve the historical save bound. 19 whole + 9 fractional digits fit exactly in decimal.
    private const long MaxRealmFood = long.MaxValue - int.MaxValue;
    public decimal RealmFood(string realm) => _realmFood.GetValueOrDefault(realm);

    private decimal CreditRealm(string realm, decimal units)
    {
        if (units <= 0 || !Peaceful(realm)) return 0;
        var previous = RealmFood(realm);
        var credited = Math.Min(MaxRealmFood - previous, units);
        _realmFood[realm] = previous + credited;
        return credited;
    }

    // One rounding per realm per delivery day. NPC traffic precedes phase changes;
    // even the last rebuilding day's shipment is ineligible. Do not touch city growth.
    private void CreditNpcFood()
    {
        var share = _balance.WarCycle!.NpcGaugeShare;
        foreach (var (realm, raw) in _npcFood)
        {
            var credited = CreditRealm(realm, WarFoodRatio.NpcCredit(raw, share, MaxRealmFood));
            NpcFoodDelivered?.Invoke(realm, raw, credited);
        }
        _npcFood.Clear();
    }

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
    private readonly record struct FoodFill(decimal Units, WarFoodRatio Product) : IComparable<FoodFill>
    {
        public int CompareTo(FoodFill other) => WarFoodRatio.CompareLogs(other.Product, WarFoodRatio.Quanta(Units),
            Product, WarFoodRatio.Quanta(other.Units));
    }

    private FoodFill? PeaceFill(string realm)
    {
        var rules = _balance.WarCycle!;
        if (!Peaceful(realm) || rules.GaugeThresholdDays <= 0 || _balance.Population.NeedPerGroup.PerDecade <= 0) return null;
        var product = RealmFoodProduct(realm);
        return product.HasDemand ? new FoodFill(RealmFood(realm), product) : null;
    }

    public bool RallyRumor(string realm) =>
        _balance.WarCycle is { Auto: true, RumorFillRatio: > 0 } && PeaceFill(realm) is { Units: > 0 } fill &&
        fill.Product.Reached(fill.Units, ThresholdScale(true));

    // Availability follows current demand and phase. Heard topics are saved separately by each inn visitor.
    internal RealmFoodSave[]? ExportRealmFood() => _realmFood.Count == 0 ? null : _realmFood
        .OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new RealmFoodSave(k.Key, k.Value)).ToArray();

    internal void RestoreRealmFood(RealmFoodSave[]? saved)
    {
        if (saved is { Length: 0 }) throw new InvalidDataException("Empty realm food list");
        foreach (var row in saved ?? [])
        {
            if (row is not { Realm: not null, Units: > 0 and <= MaxRealmFood } ||
                decimal.Round(row.Units, WarFoodRatio.Places) != row.Units || !_realms.Contains(row.Realm) ||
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
        var free = new Dictionary<string, FoodFill>();
        foreach (var realm in _realms)
            if (PeaceFill(realm) is { } fill) free.Add(realm, fill);
        // Freeze the order only. A country chosen as a defender cannot also initiate a war today.
        var attackers = free.Keys.Where(r => free[r].Units > 0 && free[r].Product.Reached(free[r].Units, ThresholdScale(false)))
            .OrderByDescending(r => free[r]).ThenBy(r => r, StringComparer.Ordinal).ToArray();
        foreach (var attacker in attackers)
        {
            if (!free.ContainsKey(attacker)) continue;
            var defender = NeighborRealms(attacker).Where(free.ContainsKey).Except(AlliesOf(attacker))
                .OrderBy(r => free[r]).ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault();
            if (defender == null) continue;
            // Preserve uncapped snapshots, not live percentages. The exact check above already proved >= 1.
            var opening = new WarOpening(attacker, defender,
                Math.Max(1, (double)free[attacker].Units / RealmThreshold(attacker)),
                (double)free[defender].Units / RealmThreshold(defender), "attack");
            if (!TryStartTension(attacker, defender, opening)) continue;
            free.Remove(attacker);
            free.Remove(defender);
        }
    }
}
