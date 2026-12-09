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
    private sealed class Stockpile(string city, double net, double target, double basePrice, double elasticity, double daily, bool pool,
        bool producer = false, string cls = "", string realm = "")
    {
        public readonly string City = city;
        public readonly bool Producer = producer;
        public readonly string Class = cls;
        public readonly string Realm = realm;
        public double Noise;                            // log price factor, random but mean-reverting
        public double Usual = 1;                        // the city's usual price for this listing (supply alone, after warm-up)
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
    private readonly Dictionary<(string Realm, string Event), int> _activeEvents = new();
    private readonly List<(string Realm, string Event)> _startedToday = new();
    private readonly HashSet<string> _warThisYear = new();
    private HashSet<string> _warLastYear = new();
    private int _dayOfYear;
    private ulong _rng;

    /// <param name="seed">Random seed for daily price noise and national events (both only when the data enables them).</param>
    public Market(Balance balance, ulong seed = 0x2545F4914F6CDD1DUL)
    {
        _balance = balance;
        _rules = balance.PriceModel;
        _rng = seed == 0 ? 1 : seed;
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
                    group.Elasticity, need, true, false, groupId, city.Realm));
            }
            foreach (var (goodId, good) in balance.Goods)
            {
                var prod = city.Prod.GetValueOrDefault(goodId) * scale;
                if (prod > 0)
                    _producers.Add((cityId, goodId), new Stockpile(cityId, prod - localUse.GetValueOrDefault(goodId),
                        _rules.TargetDays * prod, good.Base * (city.PriceLevel?.GetValueOrDefault(goodId, 1.0) ?? 1.0),
                        _rules.ForClass(good.Class), prod, false, true, good.Class, city.Realm));
                else if (pop.GroupOf(goodId) is not { } g || !needs.ContainsKey(g))
                {
                    var latent = pop.Unrequested.LatentWeight * scale;
                    // No standing shortage: the usual price is base × price_mult; dumping lowers it and it recovers slowly.
                    _side.Add((cityId, goodId), new Stockpile(cityId, 0, _rules.TargetDays * latent,
                        good.Base * pop.Unrequested.PriceMult, _rules.ForClass(good.Class), latent, false, false, good.Class, city.Realm));
                }
            }
        }
        for (var day = 0; day < _rules.WarmupDays; day++)
            AdvanceDay();
        foreach (var s in _producers.Values.Concat(_pools.Values).Concat(_side.Values))
        {
            var (lo, hi) = _rules.Band(s.Producer);
            s.Usual = s.BasePrice * Math.Clamp(Math.Pow(s.Target / Math.Max(s.Stock, 1.0), s.Elasticity), lo, hi);
        }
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

    /// <summary>base × clamp(supply ratio × daily noise × national event, band). Bands: sold here −50%~+50%, bought here −50%~+100%.</summary>
    private double PriceOf(Stockpile s, double stock)
    {
        var ratio = Math.Pow(s.Target / Math.Max(stock, 1.0), s.Elasticity) * Math.Exp(s.Noise) * EventFactor(s);
        var (lo, hi) = _rules.Band(s.Producer);
        return s.BasePrice * Math.Clamp(ratio, lo, hi);
    }

    // ── national events (user decision 2026-12-04: a whole country, never just one town) ──
    private double EventFactor(Stockpile s)
    {
        if (_rules.NationalEvents is not { Count: > 0 } events || _activeEvents.Count == 0) return 1.0;
        var f = 1.0;
        foreach (var ((realm, id), _) in _activeEvents)
            if (realm == s.Realm && events[id].Classes.Contains(s.Class))
                f *= s.Producer ? events[id].ProducerMult : events[id].ConsumerMult;
        return f;
    }

    public IReadOnlyDictionary<(string Realm, string Event), int> ActiveEvents => _activeEvents;
    public bool WarLastYear(string realm) => _warLastYear.Contains(realm);

    /// <summary>Current price ÷ this city's usual price for the listing (1 = as usual). Rumours report more than ±30%
    /// (user decision 2026-12-04). The usual price is the supply-only price after warm-up, so a city that always
    /// pays well for something is not news.</summary>
    public double Deviation(string city, string good)
    {
        var s = CanBuy(city, good) ? _producers[(city, good)] : SellTarget(city, good);
        return PriceOf(s, s.Stock) / s.Usual;
    }

    /// <summary>Events that started on the last AdvanceDay (for the log).</summary>
    public IReadOnlyList<(string Realm, string Event)> StartedToday => _startedToday;

    /// <summary>Starts an event now (debug and tests).</summary>
    public void StartEvent(string realm, string id, int days)
    {
        if (_rules.NationalEvents?.ContainsKey(id) != true) throw new ArgumentException("Unknown event", nameof(id));
        _activeEvents[(realm, id)] = days;
    }

    private void RollEvents()
    {
        _startedToday.Clear();
        foreach (var key in _activeEvents.Keys.ToList())
            if (--_activeEvents[key] <= 0) _activeEvents.Remove(key);
        if (_rules.NationalEvents is not { Count: > 0 } events) return;
        var year = _balance.Time.GameDaysPerMonth * 12;
        // A country at war this year gets the "after war" chance next year (user decision 2026-12-04: famine 10% → 50%).
        // At war = a city of the country is a war front (tension and postwar do not count).
        foreach (var (city, _) in _warState.Where(w => w.Value == "war_front")) _warThisYear.Add(_balance.Cities[city].Realm);
        if (++_dayOfYear >= year)
        {
            _dayOfYear = 0;
            _warLastYear = new HashSet<string>(_warThisYear);
            _warThisYear.Clear();
        }
        foreach (var realm in _balance.Cities.Values.Select(c => c.Realm).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            foreach (var (id, e) in events.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var chance = _warLastYear.Contains(realm) && e.ChanceAfterWar is { } w ? w : e.ChancePerYear;
                if (_activeEvents.ContainsKey((realm, id)) || NextRandom() >= chance / year) continue;
                _activeEvents[(realm, id)] = e.MinDays + (int)(NextRandom() * (e.MaxDays - e.MinDays + 1));
                _startedToday.Add((realm, id));
            }
    }

    private double NextRandom()
    {
        var z = _rng += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    private double NextGaussian() =>
        Math.Sqrt(-2.0 * Math.Log(1.0 - NextRandom())) * Math.Cos(2.0 * Math.PI * NextRandom());

    public ulong RngState { get => _rng; set => _rng = value; }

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

    /// <summary>Stocks, price noise (X|...) and active national events (E|realm|id = days left).</summary>
    public Dictionary<string, double> ExportStock()
    {
        var all = All().ToList();
        var d = all.ToDictionary(p => p.Key, p => p.Value.Stock);
        foreach (var (k, s) in all.Where(p => p.Value.Noise != 0)) d["X|" + k] = s.Noise;
        foreach (var ((realm, id), days) in _activeEvents) d[$"E|{realm}|{id}"] = days;
        foreach (var realm in _warThisYear) d[$"W|now|{realm}"] = 1;
        foreach (var realm in _warLastYear) d[$"W|last|{realm}"] = 1;
        d["Y|day"] = _dayOfYear;
        return d;
    }

    public void ImportStock(Dictionary<string, double> stock)
    {
        var all = All().ToDictionary(p => p.Key, p => p.Value);
        _activeEvents.Clear();
        _warThisYear.Clear();
        _warLastYear.Clear();
        foreach (var s in all.Values) s.Noise = 0;
        foreach (var (key, value) in stock)
        {
            if (key == "Y|day") _dayOfYear = (int)value;
            else if (key.StartsWith("W|now|", StringComparison.Ordinal)) _warThisYear.Add(key[6..]);
            else if (key.StartsWith("W|last|", StringComparison.Ordinal)) _warLastYear.Add(key[7..]);
            else if (key.StartsWith("E|", StringComparison.Ordinal))
            {
                var parts = key.Split('|');
                _activeEvents[(parts[1], parts[2])] = (int)value;
            }
            else if (key.StartsWith("X|", StringComparison.Ordinal))
            {
                if (all.TryGetValue(key[2..], out var n)) n.Noise = value;
            }
            else if (all.TryGetValue(key, out var s)) s.Stock = value;
        }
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
        var noise = _rules.Noise;
        var cap = noise is null ? 0 : Math.Log(1 + noise.Max);
        foreach (var s in _producers.Values.Concat(_pools.Values).Concat(_side.Values))
        {
            s.Stock = Math.Max(1.0, s.Stock + s.Net + (s.Target - s.Stock) * rates[s.City]);
            if (noise is { DailySd: > 0 })
                s.Noise = Math.Clamp(s.Noise * (1 - noise.Revert) + noise.DailySd * NextGaussian(), Math.Log(1 - noise.Max), cap);
        }
        RollEvents();
        var days = _balance.Population.FulfillmentEmaDays;
        foreach (var city in _balance.Cities.Keys)
        {
            var now = FulfillmentNow(city);
            _fulfillment[city] = _fulfillment.TryGetValue(city, out var f) ? f + (now - f) / days : now;
        }
    }
}
