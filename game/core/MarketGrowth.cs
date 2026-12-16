namespace Muyeok.Core;

/// <summary>
/// City population and growth (P2).
/// - User decisions 2026-12-04: grow at 70% fulfillment or more, shrink below 40%; the food gauge is one condition for
///   moving up a population tier; needs add up by tier (GOODS categories) and tab demand follows the population.
/// - Draft: checked every 30 days; +0.5%~+2% a month from 70% to 100%, −0.5%~−2% below 40%; crossing a tier needs
///   30 days of food need delivered by merchants (NPC trade does not count).
/// When the population changes the city's market is rebuilt: same stock ratios, new demand and production.
/// </summary>
public sealed partial class Market
{
    private readonly Dictionary<string, int> _pop = new();
    private readonly Dictionary<string, double> _foodDelivered = new();
    private readonly List<(int Day, string City, int From, int To)> _growthLog = new();
    private int _growthClock;

    public int Population(string city) => _pop[city];
    /// <summary>Food brought in by merchants since the city last moved up a tier (the food gauge).</summary>
    public double FoodGauge(string city) => _foodDelivered.GetValueOrDefault(city);
    /// <summary>Food the gauge needs before the city may cross its next tier.</summary>
    public double FoodGaugeGoal(string city) =>
        (_balance.Population.Growth?.GateFoodDays ?? 0) * DailyNeed(city, FoodGroup);
    public IReadOnlyList<(int Day, string City, int From, int To)> GrowthLog => _growthLog;

    private string FoodGroup => _balance.Population.NeedGroups.Keys.FirstOrDefault(g => _balance.FoodRule.Classes.Contains(g)) ?? "식료품";

    /// <summary>A merchant (player or rival) sold food here: fills the food gauge.</summary>
    public bool DeliverFood(string city, int units)
    {
        if (units < 0) throw new ArgumentOutOfRangeException(nameof(units));
        _foodDelivered[city] = FoodGauge(city) + units;
        if (units == 0 || _balance.WarCycle is not { Auto: true }) return false;
        var realm = _balance.Cities[city].Realm;
        if (!Peaceful(realm)) return false;
        var previous = RealmFood(realm);
        if (previous == MaxRealmFood) return false;
        _realmFood[realm] = Math.Min(MaxRealmFood, checked(previous + units));
        return true;
    }

    /// <summary>Next tier above the population (1,000 / 10,000 / 100,000 / 500,000), or null at the top.</summary>
    public int? NextTier(string city) => _balance.Population.Tiers.Where(t => t > _pop[city]).Cast<int?>().FirstOrDefault();

    /// <summary>Sets a city's population and rebuilds its market (debug, tests and growth).</summary>
    public void SetPopulation(string city, int pop)
    {
        if (_pop[city] == pop) return;
        _growthLog.Add((Day, city, _pop[city], pop));
        _pop[city] = pop;
        BuildCity(city);
    }

    private void GrowCities(bool stagger = false)
    {
        if (_balance.Population.Growth is not { } g) return;
        if (++_growthClock >= g.CheckDays) _growthClock = 0;
        else if (!stagger) return;
        var p = _balance.Population;
        foreach (var city in _orderedCities)
        {
            if (stagger && !Due(city, g.CheckDays)) continue;
            var f = Fulfillment(city);
            var pop = _pop[city];
            double rate = 0;
            if (f >= p.GrowAt) rate = g.GrowMin + (g.GrowMax - g.GrowMin) * Math.Min(1, (f - p.GrowAt) / (1 - p.GrowAt));
            else if (f < p.ShrinkBelow) rate = -(g.ShrinkMin + (g.ShrinkMax - g.ShrinkMin) * Math.Min(1, (p.ShrinkBelow - f) / p.ShrinkBelow));
            if (rate == 0) continue;
            var next = Math.Max(g.MinPop, (int)Math.Round(pop * (1 + rate)));
            if (next == pop) next = pop + Math.Sign(rate);
            if (rate > 0 && NextTier(city) is { } tier && next >= tier)
            {
                // Crossing a tier needs the food gauge (user decision 2026-12-04); it is spent when the city moves up.
                if (FoodGauge(city) < FoodGaugeGoal(city)) next = tier - 1;
                else _foodDelivered[city] = 0;
            }
            if (next != pop) SetPopulation(city, Math.Max(g.MinPop, next));
        }
    }

    /// <summary>(Re)builds a city's stockpiles for its current population. Existing listings keep their stock ratio,
    /// noise and recovery; new listings start at their usual level.</summary>
    private void BuildCity(string cityId)
    {
        var oldPoolCount = _pools.Count;
        var oldSideCount = _side.Count;
        _dailyPiles = null; // population changes can add, remove or reorder listings
        var city = _balance.Cities[cityId];
        var pop = _balance.Population;
        var people = _pop[cityId];
        var old = new Dictionary<string, Stockpile>();
        foreach (var k in _producers.Keys.Where(k => k.City == cityId).ToList()) { old["P|" + k.Good] = _producers[k]; _producers.Remove(k); }
        foreach (var k in _pools.Keys.Where(k => k.City == cityId).ToList()) { old["N|" + k.Group] = _pools[k]; _pools.Remove(k); }
        foreach (var k in _side.Keys.Where(k => k.City == cityId).ToList()) { old["S|" + k.Good] = _side[k]; _side.Remove(k); }
        foreach (var k in _inputs.Keys.Where(k => k.City == cityId).ToList()) { old["W|" + k.Good] = _inputs[k]; _inputs.Remove(k); }
        var scale = pop.Scale(people);
        var needs = pop.Needs(people);
        var localUse = new Dictionary<string, double>();
        var built = new Dictionary<string, Stockpile>();
        foreach (var (groupId, opensAt) in needs)
        {
            var group = pop.NeedGroups[groupId];
            var need = pop.GroupNeed(people, (int)opensAt);
            // Local production feeds the city's own need first, split by output (food towns feed themselves).
            var local = group.Goods.ToDictionary(g => g, g => city.Prod.GetValueOrDefault(g) * scale);
            var totalLocal = local.Values.Sum();
            var supplied = Math.Min(need, totalLocal);
            foreach (var (g, p) in local.Where(x => x.Value > 0))
                localUse[g] = supplied * p / totalLocal;
            var s = new Stockpile(cityId, supplied - need, _rules.TargetDays * need, 1.0,
                group.Elasticity, need, true, false, groupId, city.Realm);
            _pools.Add((cityId, groupId), s);
            built["N|" + groupId] = s;
        }
        foreach (var (goodId, good) in _balance.Goods)
        {
            var prod = city.Prod.GetValueOrDefault(goodId) * scale;
            if (prod > 0)
            {
                var s = new Stockpile(cityId, prod - localUse.GetValueOrDefault(goodId),
                    _rules.TargetDays * prod, good.Base * (city.PriceLevel?.GetValueOrDefault(goodId, 1.0) ?? 1.0),
                    _rules.ForClass(good.Class), prod, false, true, good.Class, city.Realm, goodId);
                s.Household = localUse.GetValueOrDefault(goodId);
                if (pop.GroupOf(goodId) is { } groupId) s.Pool = _pools.GetValueOrDefault((cityId, groupId));
                _producers.Add((cityId, goodId), s);
                built["P|" + goodId] = s;
            }
            else if (pop.GroupOf(goodId) is not { } g || !needs.ContainsKey(g))
            {
                var latent = pop.Unrequested.LatentWeight * scale;
                // No standing shortage: the usual price is base × price_mult; dumping lowers it and it recovers slowly.
                var s = new Stockpile(cityId, 0, _rules.TargetDays * latent,
                    good.Base * pop.Unrequested.PriceMult, _rules.ForClass(good.Class), latent, false, false, good.Class, city.Realm, goodId);
                _side.Add((cityId, goodId), s);
                built["S|" + goodId] = s;
            }
        }
        BuildWorkshops(cityId, built);
        // Workshop inputs replace temporary side listings. Free dictionary slots are not in a save:
        // later growth would reuse them differently and change the price-noise and NPC traversal order.
        if (old.Count > 0 && Roads.Progress != null)
        {
            if (_side.Count < oldSideCount || _workshops.ContainsKey(cityId)) Compact(_side);
            if (_pools.Count < oldPoolCount) Compact(_pools);
        }
        foreach (var (_, pile) in built) pile.CityIndex = _phase[cityId];
        IndexCity(cityId);
        // Preserve the dictionary's summation order, including when population changes rebuild the city.
        _cityPools[cityId] = _pools.Where(x => x.Key.City == cityId).Select(x => x.Value).ToArray();
        _listings[cityId] = _balance.Goods.Keys.Where(g => HasListing(cityId, g)).ToArray();
        if (old.Count == 0) return;   // first build: the warm-up settles stocks and usual prices
        foreach (var (key, s) in built)
        {
            var (lo, hi) = _rules.Band(s.Producer);
            var usualStock = Math.Max(1.0, s.Target + s.Net / _rules.BackgroundTradeRate);
            s.Usual = s.BasePrice * Math.Clamp(Math.Pow(s.Target / usualStock, s.Elasticity), lo, hi);
            if (old.TryGetValue(key, out var o))
            {
                s.Stock = s.Workshop || s.Processed ? o.Stock : Math.Max(1.0, o.Stock / o.Target * s.Target);
                s.Made = o.Made;
                s.Noise = o.Noise; s.RecoverMult = o.RecoverMult; s.RecoverDays = o.RecoverDays;
            }
            else s.Stock = usualStock;
        }
        UpdateEventMults();
    }

    private static void Compact<T>(Dictionary<(string, string), T> table)
    {
        var entries = table.ToArray();
        table.Clear();
        foreach (var (key, value) in entries) table.Add(key, value);
    }

    private void ExportGrowth(Dictionary<string, double> d)
    {
        d["G|clock"] = _growthClock;
        foreach (var (city, pop) in _pop) d["POP|" + city] = pop;
        foreach (var (city, food) in _foodDelivered) d["FG|" + city] = food;
    }

    /// <summary>Population first (it rebuilds the market), then the saved stocks overwrite the rebuilt ones.</summary>
    private void ImportPopulation(Dictionary<string, double> d)
    {
        _foodDelivered.Clear();
        foreach (var (key, value) in d)
        {
            if (key.StartsWith("POP|", StringComparison.Ordinal)) SetPopulation(key[4..], (int)value);
            else if (key.StartsWith("FG|", StringComparison.Ordinal)) _foodDelivered[key[3..]] = value;
            else if (key == "G|clock") _growthClock = (int)value;
        }
        _growthLog.Clear();
    }
}
