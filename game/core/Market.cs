namespace Muyeok.Core;

/// <summary>
/// City markets (user decisions 2026-12-04):
/// - Producers: a city sells only what it produces. Production first covers the city's own need for that group.
/// - Need pools: a city asks for need groups (food, building materials, ...), not single goods. Any good of the
///   group fills the need; goods brought in are used up by the city.
/// - Side markets: goods the city neither produces nor asks for can still be sold, only cheaper.
/// Every stock follows: stock += net + (target − stock) × NPC flow rate (invisible AI trade).
/// </summary>
public sealed class Market
{
    private sealed class Stockpile(string city, double net, double target, double basePrice, double elasticity, double daily, bool pool)
    {
        public readonly string City = city;
        public double Stock = target;
        public readonly double Target = target;
        public readonly double Net = net;
        public readonly double BasePrice = basePrice;   // pools price per good: good base × ratio
        public readonly double Elasticity = elasticity;
        public readonly double Daily = daily;           // production (producer), need (pool) or latent demand (side)
        public readonly bool IsPool = pool;
    }

    private readonly Balance _balance;
    private readonly PriceRules _rules;
    private readonly Dictionary<(string City, string Good), Stockpile> _producers = new();
    private readonly Dictionary<(string City, string Group), Stockpile> _pools = new();
    private readonly Dictionary<(string City, string Good), Stockpile> _side = new();
    private readonly Dictionary<(string, string), string> _roadState = new();
    private readonly Dictionary<string, string> _warState = new();
    private readonly Dictionary<string, double> _fulfillment = new();

    public Market(Balance balance)
    {
        _balance = balance;
        _rules = balance.PriceModel;
        var pop = balance.Population;
        foreach (var (cityId, city) in balance.Cities)
        {
            var scale = pop.Scale(city.Pop);
            var needs = pop.Needs(city);
            var localUse = new Dictionary<string, double>();
            foreach (var (groupId, opensAt) in needs)
            {
                var group = pop.NeedGroups[groupId];
                var need = pop.GroupNeed(city.Pop, (int)opensAt);
                // Local production feeds the city's own need first, split by output (food towns feed themselves).
                var local = group.Goods.ToDictionary(g => g, g => city.Prod.GetValueOrDefault(g) * scale);
                var totalLocal = local.Values.Sum();
                var supplied = Math.Min(need, totalLocal);
                foreach (var (g, p) in local.Where(x => x.Value > 0))
                    localUse[g] = supplied * p / totalLocal;
                _pools.Add((cityId, groupId), new Stockpile(cityId, supplied - need, _rules.TargetDays * need, 1.0,
                    group.Elasticity, need, true));
            }
            foreach (var (goodId, good) in balance.Goods)
            {
                var prod = city.Prod.GetValueOrDefault(goodId) * scale;
                if (prod > 0)
                    _producers.Add((cityId, goodId), new Stockpile(cityId, prod - localUse.GetValueOrDefault(goodId),
                        _rules.TargetDays * prod, good.Base, _rules.ForClass(good.Class), prod, false));
                else if (pop.GroupOf(goodId) is not { } g || !needs.ContainsKey(g))
                {
                    var latent = pop.Unrequested.LatentWeight * scale;
                    // No standing shortage: the usual price is base × price_mult; dumping lowers it and it recovers slowly.
                    _side.Add((cityId, goodId), new Stockpile(cityId, 0, _rules.TargetDays * latent,
                        good.Base * pop.Unrequested.PriceMult, _rules.ForClass(good.Class), latent, false));
                }
            }
        }
        for (var day = 0; day < _rules.WarmupDays; day++)
            AdvanceDay();
    }

    // ── what can be traded ─────────────────────────────────────────────────
    /// <summary>A city sells only what it produces (user decision 2026-12-04).</summary>
    public bool CanBuy(string city, string good) => _producers.ContainsKey((city, good));
    /// <summary>The city asks for the good's need group.</summary>
    public bool Accepts(string city, string good) =>
        _balance.Population.GroupOf(good) is { } g && _pools.ContainsKey((city, g));
    /// <summary>Neither produced nor asked for: sell-only, cheaper.</summary>
    public bool IsSellOnly(string city, string good) => _side.ContainsKey((city, good));
    /// <summary>Goods with a real local market (sold by the city or asked for).</summary>
    public bool HasListing(string city, string good) => CanBuy(city, good) || Accepts(city, good);
    public bool CanSell(string city, string good) => HasListing(city, good) || IsSellOnly(city, good);
    public int Count => _balance.Cities.Keys.Sum(c => _balance.Goods.Keys.Count(g => HasListing(c, g)));
    public IEnumerable<string> Needs(string city) => _pools.Keys.Where(k => k.City == city).Select(k => k.Group);

    // ── buying (producer side) ─────────────────────────────────────────────
    public double BuyStock(string city, string good) => _producers[(city, good)].Stock;
    public double BuyPriceAt(string city, string good, double stock) => PriceOf(_producers[(city, good)], stock);
    public double BuyPrice(string city, string good) => BuyPriceAt(city, good, BuyStock(city, good));

    public void RemoveStock(string city, string good, int units)
    {
        var s = _producers[(city, good)];
        if (units <= 0 || units > s.Stock)
            throw new ArgumentOutOfRangeException(nameof(units));
        s.Stock -= units;
    }

    // ── selling (need pool, else producer, else side) ──────────────────────
    private Stockpile SellTarget(string city, string good)
    {
        if (_balance.Population.GroupOf(good) is { } g && _pools.TryGetValue((city, g), out var pool)) return pool;
        if (_producers.TryGetValue((city, good), out var prod)) return prod;
        return _side[(city, good)];
    }

    public double SellStock(string city, string good) => SellTarget(city, good).Stock;

    /// <summary>Price for one unit at the given sell-side stock. A city that produces the good pays at most
    /// resale_cap (90%) of its own selling price, so buying and reselling on the spot loses money.</summary>
    public double SellPriceAt(string city, string good, double stock)
    {
        var target = SellTarget(city, good);
        var price = PriceOf(target, stock) * (target.IsPool ? _balance.Goods[good].Base : 1.0);
        if (_producers.TryGetValue((city, good), out var self) && self == target)
            return price * _balance.Population.ResaleCap;
        return _producers.TryGetValue((city, good), out var own) && own != target
            ? Math.Min(price, PriceOf(own, own.Stock) * _balance.Population.ResaleCap) : price;
    }

    public double SellPrice(string city, string good) => SellPriceAt(city, good, SellStock(city, good));
    internal void AddStock(string city, string good, int units) => SellTarget(city, good).Stock += units;

    // ── display helpers ────────────────────────────────────────────────────
    /// <summary>Buy price where the city sells the good, otherwise what it pays.</summary>
    public double Price(string city, string good) => CanBuy(city, good) ? BuyPrice(city, good) : SellPrice(city, good);
    public double Stock(string city, string good) => CanBuy(city, good) ? BuyStock(city, good) : SellStock(city, good);
    internal double PriceAt(string city, string good, double stock) =>
        CanBuy(city, good) ? BuyPriceAt(city, good, stock) : SellPriceAt(city, good, stock);

    public double DailyProduction(string city, string good) => _producers.TryGetValue((city, good), out var p) ? p.Daily : 0;
    public double DailyNeed(string city, string group) => _pools.TryGetValue((city, group), out var p) ? p.Daily : 0;

    private double PriceOf(Stockpile s, double stock)
    {
        var ratio = Math.Pow(s.Target / Math.Max(stock, 1.0), s.Elasticity);
        return s.BasePrice * Math.Clamp(ratio, _rules.MinRatio, _rules.MaxRatio);
    }

    // ── fulfillment ────────────────────────────────────────────────────────
    public double NeedFulfillment(string city, string group) =>
        _pools.TryGetValue((city, group), out var p) ? Math.Min(1.0, p.Stock / p.Target) : 1.0;

    /// <summary>Need-weighted min(1, stock ÷ target) today.</summary>
    public double FulfillmentNow(string city)
    {
        double sum = 0, weight = 0;
        foreach (var p in _pools.Where(x => x.Key.City == city).Select(x => x.Value))
        {
            sum += p.Daily * Math.Min(1.0, p.Stock / p.Target);
            weight += p.Daily;
        }
        return weight == 0 ? 1.0 : sum / weight;
    }

    /// <summary>30-day moving average of fulfillment (growth uses this from P2).</summary>
    public double Fulfillment(string city) => _fulfillment.TryGetValue(city, out var f) ? f : FulfillmentNow(city);

    // ── NPC flow ───────────────────────────────────────────────────────────
    private static (string, string) Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

    /// <summary>Road state: normal, raided or blocked (Fable fix A(4)).</summary>
    public void SetRoadState(string a, string b, string state)
    {
        if (!_balance.BackgroundTrade.RoadOpenness.ContainsKey(state)) throw new ArgumentException("Unknown road state", nameof(state));
        _roadState[Key(a, b)] = state;
    }

    public void SetWarState(string city, string state)
    {
        if (!_balance.BackgroundTrade.WarFactor.ContainsKey(state)) throw new ArgumentException("Unknown war state", nameof(state));
        _warState[city] = state;
    }

    /// <summary>NPC distribution rate for a city: base × open-road share × war factor.</summary>
    public double FlowRate(string city)
    {
        var bt = _balance.BackgroundTrade;
        var roads = _balance.Routes.Where(r => r.A == city || r.B == city).ToList();
        var openness = roads.Count == 0 ? 1.0 : roads.Average(r =>
            bt.RoadOpenness[_roadState.GetValueOrDefault(Key(r.A, r.B), "normal")]);
        var war = bt.WarFactor[_warState.GetValueOrDefault(city, "peace")];
        return _rules.BackgroundTradeRate * openness * war;
    }

    private IEnumerable<KeyValuePair<string, Stockpile>> All() =>
        _producers.Select(p => new KeyValuePair<string, Stockpile>($"P|{p.Key.City}|{p.Key.Good}", p.Value))
            .Concat(_pools.Select(p => new KeyValuePair<string, Stockpile>($"N|{p.Key.City}|{p.Key.Group}", p.Value)))
            .Concat(_side.Select(p => new KeyValuePair<string, Stockpile>($"S|{p.Key.City}|{p.Key.Good}", p.Value)));

    public Dictionary<string, double> ExportStock() => All().ToDictionary(p => p.Key, p => p.Value.Stock);

    public void ImportStock(Dictionary<string, double> stock)
    {
        var all = All().ToDictionary(p => p.Key, p => p.Value);
        foreach (var (key, value) in stock)
            if (all.TryGetValue(key, out var s)) s.Stock = value;
    }

    public Dictionary<string, double> ExportFulfillment() => new(_fulfillment);

    public void ImportFulfillment(Dictionary<string, double>? state)
    {
        if (state is null) return;
        foreach (var (k, v) in state) _fulfillment[k] = v;
    }

    public void AdvanceDay()
    {
        var rates = _balance.Cities.Keys.ToDictionary(c => c, FlowRate);
        foreach (var s in _producers.Values.Concat(_pools.Values).Concat(_side.Values))
            s.Stock = Math.Max(1.0, s.Stock + s.Net + (s.Target - s.Stock) * rates[s.City]);
        var days = _balance.Population.FulfillmentEmaDays;
        foreach (var city in _balance.Cities.Keys)
        {
            var now = FulfillmentNow(city);
            _fulfillment[city] = _fulfillment.TryGetValue(city, out var f) ? f + (now - f) / days : now;
        }
    }
}
