namespace Muyeok.Core;

/// <summary>
/// City markets (user decisions 2026-12-04):
/// - Producers: a city sells only what it produces. Production first covers the city's own need for that group.
/// - Need pools: a city asks for need groups (food, building materials, ...), not single goods. Any good of the
///   group fills the need; goods brought in are used up by the city.
/// - Side markets: goods the city neither produces nor asks for can still be sold, only cheaper.
/// Every stock follows: stock += net + (target − stock) × NPC flow rate (invisible AI trade).
/// </summary>
public sealed partial class Market
{
    private sealed class Stockpile(string city, double net, double target, double basePrice, double elasticity, double daily, bool pool,
        bool producer = false, string cls = "", string realm = "", string good = "")
    {
        public readonly string Good = good;             // "" for need pools
        public double EventMult = 1;                    // target price multiplier from national events today
        public double RecoverMult = 1;                  // NPC flow multiplier while recovering after an event
        public int RecoverDays;
        public readonly string City = city;
        public int CityIndex;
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
        public double Household;
        public Stockpile? Pool;
        public double Made = producer ? daily : 0;
        public double Used;
        public double EffectiveNet = net;
        public bool Processed;
        public bool Workshop;
        // Exact fixed point observed on an uneventful day. A different stock, net or rate wakes it.
        public double RestStock = double.NaN, RestNet, RestRate;
        public double DepthAfterSale(double units) => Math.Pow(Target / (Target + units), Elasticity);
    }

    private readonly Balance _balance;
    internal WorldRoads Roads { get; }
    private readonly PriceRules _rules;
    private readonly Dictionary<(string City, string Good), Stockpile> _producers = new();
    private readonly Dictionary<(string City, string Group), Stockpile> _pools = new();
    private readonly Dictionary<(string City, string Good), Stockpile> _side = new();
    private readonly Dictionary<(string, string), string> _roadState = new();
    private readonly Dictionary<string, string> _warState = new();
    private readonly Dictionary<string, double> _fulfillment = new();
    private readonly Dictionary<string, Stockpile[]> _cityPools = new();
    private readonly Dictionary<string, string[]> _listings = new();
    private readonly Dictionary<string, (string A, string B)[]> _cityRoads = new();
    private (string A, string B)[] _builtRoads = [];
    private readonly (double Rate, int Days)[] _flowRates;
    private readonly double[] _cityRates;
    private readonly string[] _orderedCities;
    private readonly Dictionary<string, int> _phase = new();
    private int _scheduleDay;
    private Stockpile[]? _dailyPiles;
    private ulong _rng;
    private bool _warming;

    /// <param name="seed">Random seed for daily price noise and national events (both only when the data enables them).</param>
    public Market(Balance balance, ulong seed = 0x2545F4914F6CDD1DUL)
    {
        _balance = balance;
        Roads = new WorldRoads(balance);
        _rules = balance.PriceModel;
        foreach (var good in balance.Goods.Keys) _goodIndex.Add(good, _goodIndex.Count);
        _orderedCities = balance.Cities.Keys.Order(StringComparer.Ordinal).ToArray();
        _flowRates = new (double, int)[_orderedCities.Length];
        _cityRates = new double[_orderedCities.Length];
        InitEventTables();
        RefreshRoads();
        if (balance.Travel.Tiered) Roads.Changed += RefreshRoads;
        for (var i = 0; i < _orderedCities.Length; i++) _phase[_orderedCities[i]] = i;
        _rng = seed == 0 ? 1 : seed;
        foreach (var (cityId, city) in balance.Cities)
        {
            _pop[cityId] = city.Pop;
            BuildCity(cityId);
        }
        // Preserve the R1 initialization order; normalize free slots only after the last workshop.
        if (Roads.Progress != null) Compact(_side);
        // Warm-up settles the stocks only: no noise, no events (the game starts on day 0 of year 1).
        _warming = true;
        for (var day = 0; day < _rules.WarmupDays; day++)
            AdvanceDay();
        _warming = false;
        foreach (var s in AllPiles())
        {
            var (lo, hi) = _rules.Band(s.Producer);
            s.Usual = s.BasePrice * Math.Clamp(Math.Pow(s.Target / Math.Max(s.Stock, 1.0), s.Elasticity), lo, hi);
        }
    }

    internal ReadOnlySpan<(string A, string B)> CityRoads(string city) => _cityRoads[city];

    private void RefreshRoads()
    {
        // Stable survey order: only crossing the offroad boundary changes adjacency.
        var built = Roads.Routes.Where(r => !r.Offroad).Select(r => (r.A, r.B));
        if (_cityRoads.Count != 0 && _builtRoads.SequenceEqual(built)) return;
        _builtRoads = built.ToArray();
        foreach (var city in _orderedCities)
            _cityRoads[city] = _builtRoads.Where(r => r.A == city || r.B == city).ToArray();
        Array.Fill(_cityRates, double.NaN);
        if (EventData != null)
            foreach (var realm in _realms) _neighbors[realm] = NeighborRealms(realm).ToArray();
        RefreshWarRoads();
    }

    // ── what can be traded ─────────────────────────────────────────────────
    /// <summary>A city sells only what it produces (user decision 2026-12-04).</summary>
    public bool CanBuy(string city, string good) => _producers.ContainsKey((city, good));
    /// <summary>The city asks for the good's need group.</summary>
    public bool Accepts(string city, string good) =>
        _inputs.ContainsKey((city, good)) || _balance.Population.GroupOf(good) is { } g && _pools.ContainsKey((city, g));
    /// <summary>Neither produced nor asked for: sell-only, cheaper.</summary>
    public bool IsSellOnly(string city, string good) => _side.ContainsKey((city, good));
    /// <summary>Goods with a real local market (sold by the city or asked for).</summary>
    public bool HasListing(string city, string good) => CanBuy(city, good) || Accepts(city, good);
    internal ReadOnlySpan<string> Listings(string city) => _listings[city];
    public bool CanSell(string city, string good) => HasListing(city, good) || IsSellOnly(city, good);
    public int Count => _balance.Cities.Keys.Sum(c => _balance.Goods.Keys.Count(g => HasListing(c, g)));
    public IEnumerable<string> Needs(string city) => _pools.Keys.Where(k => k.City == city).Select(k => k.Group);

    // ── buying (producer side) ─────────────────────────────────────────────
    public double BuyStock(string city, string good) => _markets[city].Goods[_goodIndex[good]].Producer?.Stock
        ?? throw new KeyNotFoundException($"No producer: {city}/{good}");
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
        return _markets[city].Goods[_goodIndex[good]].Target
            ?? throw new KeyNotFoundException($"No buyer: {city}/{good}");
    }

    public double SellStock(string city, string good) => SellTarget(city, good).Stock;

    /// <summary>Price for one unit at the given sell-side stock. A city that produces the good pays at most
    /// resale_cap (90%) of its own selling price, so buying and reselling on the spot loses money.</summary>
    public double SellPriceAt(string city, string good, double stock)
    {
        var target = SellTarget(city, good);
        if (target.Workshop) return SellCurve(city, good)(stock);
        var price = PriceOf(target, stock) * (target.IsPool ? _balance.Goods[good].Base : 1.0);
        if (_producers.TryGetValue((city, good), out var self) && self == target)
            return price * _balance.Population.ResaleCap;
        return _producers.TryGetValue((city, good), out var own) && own != target
            ? Math.Min(price, PriceOf(own, own.Stock) * _balance.Population.ResaleCap) : price;
    }

    public double SellPrice(string city, string good) => SellPriceAt(city, good, SellStock(city, good));

    /// <summary>The price as a function of stock for one good in one city with every lookup done once: same values as
    /// <see cref="BuyPriceAt"/> / <see cref="SellPriceAt"/>, for quoting big lots unit by unit.</summary>
    internal Func<double, double> BuyCurve(string city, string good) => Curve(_producers[(city, good)]);

    internal Func<double, double> SellCurve(string city, string good)
    {
        var target = SellTarget(city, good);
        var mult = target.IsPool ? _balance.Goods[good].Base : 1.0;
        var curve = Curve(target);
        if (target.Workshop && HouseholdFor(city, good) is { } household)
        {
            var split = target.Stock + WorkshopRoom(target);
            var householdStart = household.Stock;
            var householdCurve = Curve(household);
            var householdBase = _balance.Goods[good].Base;
            var workshopCeiling = curve(target.Target);
            // Keep adjacent unit prices non-increasing even if the household pool is more depleted.
            var resaleCeiling = _producers.TryGetValue((city, good), out var producer)
                ? PriceOf(producer, producer.Stock) * _balance.Population.ResaleCap : double.PositiveInfinity;
            return stock => Math.Min(resaleCeiling, stock > split || (stock == split && split == target.Stock)
                ? Math.Min(workshopCeiling, householdCurve(householdStart + stock - split) * householdBase)
                : curve(stock));
        }
        if (!_producers.TryGetValue((city, good), out var own)) return stock => curve(stock) * mult;
        var cap = _balance.Population.ResaleCap;
        if (own == target) return stock => curve(stock) * mult * cap;
        var ceiling = PriceOf(own, own.Stock) * cap;
        return stock => Math.Min(curve(stock) * mult, ceiling);
    }

    private Func<double, double> Curve(Stockpile s)
    {
        var (lo, hi) = _rules.Band(s.Producer);
        var noise = Math.Exp(s.Noise);
        var target = s.Target;
        var elasticity = s.Elasticity;
        var basePrice = s.BasePrice;
        return stock => basePrice * Math.Clamp(Math.Pow(target / Math.Max(stock, 1.0), elasticity) * noise, lo, hi);
    }

    // ── what a trader knows without seeing the market (rivals trade like people, user decision 2026-12-10) ──
    /// <summary>The city's usual price for a good it sells (supply alone, after warm-up): the level traders know of,
    /// without today's stock or noise.</summary>
    public double UsualBuyPrice(string city, string good) => _producers[(city, good)].Usual;
    /// <summary>The city's usual price for a good brought to it.</summary>
    public double UsualSellPrice(string city, string good)
    {
        var s = SellTarget(city, good);
        return s.Usual * (s.IsPool ? _balance.Goods[good].Base : 1.0);
    }
    /// <summary>How much of a good a city usually has for sale.</summary>
    public double NormalStock(string city, string good) => _producers[(city, good)].Target;
    /// <summary>How much the price of a good rises once <paramref name="units"/> are bought there, judged at the
    /// market's usual size (what an experienced trader knows of a market's depth).</summary>
    public double BuyDepth(string city, string good, double units)
    {
        var s = _producers[(city, good)];
        return Math.Pow(s.Target / Math.Max(1.0, s.Target - units), s.Elasticity);
    }
    /// <summary>How much a city's price falls once <paramref name="units"/> are brought in, same idea.</summary>
    public double SellDepth(string city, string good, double units) => SellTarget(city, good).DepthAfterSale(units);

    // Resolve the destination only once for a series of hypothetical lot sizes. No live stock is read.
    internal Func<double, double> SellDepthCurve(string city, string good) => SellTarget(city, good).DepthAfterSale;

    // Return how many units went to the ordinary market rather than a workshop.
    internal int AddStock(string city, string good, int units)
    {
        var target = SellTarget(city, good);
        if (!target.Workshop || units <= 0) { target.Stock += units; return units; }
        if (HouseholdFor(city, good) is not { } household) { target.Stock += units; return 0; }
        var store = (int)Math.Min(units, WorkshopRoom(target));
        target.Stock += store;
        household.Stock += units - store;
        return units - store;
    }

    // ── display helpers ────────────────────────────────────────────────────
    /// <summary>Buy price where the city sells the good, otherwise what it pays.</summary>
    public double Price(string city, string good)
    {
        if (_producers.TryGetValue((city, good), out var own)) return PriceOf(own, own.Stock);
        var target = SellTarget(city, good);
        // A single observation does not need SellCurve's delegates. With no producer there
        // is no resale cap. Use the exact workshop split and stock arithmetic of SellCurve.
        if (target.Workshop && HouseholdFor(city, good) is { } household)
        {
            var split = target.Stock + WorkshopRoom(target);
            if (target.Stock >= split)
                return Math.Min(PriceOf(target, target.Target),
                    PriceOf(household, household.Stock + target.Stock - split) * _balance.Goods[good].Base);
        }
        return PriceOf(target, target.Stock) * (target.IsPool ? _balance.Goods[good].Base : 1.0);
    }
    public double Stock(string city, string good) => CanBuy(city, good) ? BuyStock(city, good) : SellStock(city, good);
    internal double PriceAt(string city, string good, double stock) =>
        CanBuy(city, good) ? BuyPriceAt(city, good, stock) : SellPriceAt(city, good, stock);

    public double DailyProduction(string city, string good) => _producers.TryGetValue((city, good), out var p) ? p.Daily : 0;
    public double DailyNeed(string city, string group) => _pools.TryGetValue((city, group), out var p) ? p.Daily : 0;
    internal double NeedShortage(string city, string group) => _pools.TryGetValue((city, group), out var p) ? Math.Max(0, p.Target - p.Stock) : 0;

    /// <summary>base × clamp(supply ratio × daily noise, band). Bands: sold here −50%~+50%, bought here −50%~+100%.
    /// National events act on the stock (see MarketEvents.cs), so goods brought in pull the price back.</summary>
    private double PriceOf(Stockpile s, double stock)
    {
        var ratio = Math.Pow(s.Target / Math.Max(stock, 1.0), s.Elasticity) * Math.Exp(s.Noise);
        var (lo, hi) = _rules.Band(s.Producer);
        return s.BasePrice * Math.Clamp(ratio, lo, hi);
    }

    /// <summary>Current price ÷ this city's usual price for the listing (1 = as usual). Rumours report more than ±30%
    /// (user decision 2026-12-04). The usual price is the supply-only price after warm-up, so a city that always
    /// pays well for something is not news.</summary>
    public double Deviation(string city, string good)
    {
        var s = CanBuy(city, good) ? _producers[(city, good)] : SellTarget(city, good);
        return PriceOf(s, s.Stock) / s.Usual;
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
        if (!_cityPools.TryGetValue(city, out var pools)) return 1.0;
        foreach (var p in pools)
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
        if (_phase.TryGetValue(a, out var i)) _cityRates[i] = double.NaN;
        if (_phase.TryGetValue(b, out var j)) _cityRates[j] = double.NaN;
    }

    public void SetWarState(string city, string state)
    {
        if (!_balance.BackgroundTrade.WarFactor.ContainsKey(state)) throw new ArgumentException("Unknown war state", nameof(state));
        _warState[city] = state;
        if (_phase.TryGetValue(city, out var i)) _cityRates[i] = double.NaN;
    }

    /// <summary>NPC distribution rate for a city: base × open-road share × war factor × national events.</summary>
    public double FlowRate(string city)
    {
        ref var rate = ref _cityRates[_phase[city]];
        if (!double.IsNaN(rate)) return rate;
        var events = _active.Count == 0 ? 1.0 : EventFlowMult(_balance.Cities[city].Realm);
        var bt = _balance.BackgroundTrade;
        var roads = _cityRoads[city];
        double sum = 0;
        foreach (var r in roads) sum += bt.RoadOpenness[_roadState.GetValueOrDefault(Key(r.A, r.B), "normal")];
        var openness = roads.Length == 0 ? 1.0 : sum / roads.Length;
        var war = bt.WarFactor[_warState.GetValueOrDefault(city, "peace")];
        return rate = _rules.BackgroundTradeRate * openness * war * events;
    }

    private IEnumerable<KeyValuePair<string, Stockpile>> All() =>
        _producers.Select(p => new KeyValuePair<string, Stockpile>($"P|{p.Key.City}|{p.Key.Good}", p.Value))
            .Concat(_pools.Select(p => new KeyValuePair<string, Stockpile>($"N|{p.Key.City}|{p.Key.Group}", p.Value)))
            .Concat(_side.Select(p => new KeyValuePair<string, Stockpile>($"S|{p.Key.City}|{p.Key.Good}", p.Value)))
            .Concat(_inputs.Select(p => new KeyValuePair<string, Stockpile>($"W|{p.Key.City}|{p.Key.Good}", p.Value)));

    /// <summary>Stocks, price noise (X|...) and active national events (E|realm|id = days left).</summary>
    public Dictionary<string, double> ExportStock()
    {
        var all = All().ToList();
        var d = all.ToDictionary(p => p.Key, p => p.Value.Stock);
        foreach (var (k, s) in all.Where(p => p.Value.Noise != 0)) d["X|" + k] = s.Noise;
        foreach (var (k, s) in all.Where(p => p.Value.RecoverDays > 0))
        {
            d["R|" + k] = s.RecoverMult;
            d["RD|" + k] = s.RecoverDays;
        }
        ExportEvents(d);
        ExportGrowth(d);
        if (_scheduleDay != 0) d["T|day"] = _scheduleDay;
        return d;
    }

    public void ImportStock(Dictionary<string, double> stock)
    {
        _scheduleDay = (int)stock.GetValueOrDefault("T|day");
        ImportPopulation(stock);
        var all = All().ToDictionary(p => p.Key, p => p.Value);
        foreach (var s in all.Values) { s.Noise = 0; s.RecoverDays = 0; s.RecoverMult = 1; }
        ResetEvents();
        foreach (var (key, value) in stock)
        {
            if (key.StartsWith("POP|", StringComparison.Ordinal) || key.StartsWith("FG|", StringComparison.Ordinal) || key == "G|clock") continue;
            if (ImportEvent(key, value)) continue;
            if (key.StartsWith("RD|", StringComparison.Ordinal))
            {
                if (all.TryGetValue(key[3..], out var rd)) rd.RecoverDays = (int)value;
            }
            else if (key.StartsWith("R|", StringComparison.Ordinal))
            {
                if (all.TryGetValue(key[2..], out var rm)) rm.RecoverMult = value;
            }
            else if (key.StartsWith("X|", StringComparison.Ordinal))
            {
                if (all.TryGetValue(key[2..], out var n)) n.Noise = value;
            }
            else if (all.TryGetValue(key, out var s)) s.Stock = value;
        }
        UpdateEventMults();
    }

    public Dictionary<string, double> ExportFulfillment() => new(_fulfillment);

    public void ImportFulfillment(Dictionary<string, double>? state)
    {
        if (state is null) return;
        foreach (var (k, v) in state) _fulfillment[k] = v;
    }

    // Distribute work across an interval by stable city ID, independently of event rolls and save order.
    private bool Due(string city, int period) => period <= 1 ||
        _scheduleDay % period == (long)_phase[city] * period / _orderedCities.Length;

    public void AdvanceDay(bool offline = false)
    {
        if (!_warming && _balance.WorkshopNpcSupply != null) AdvanceWorkshopSupply();
        var schedule = _balance.Schedule;
        var stagger = !_warming && (schedule.Enabled || offline && schedule.OfflineBatch);
        var npcDays = stagger ? Math.Max(1, schedule.NpcDays) : 1;
        var fulfillmentDays = stagger ? Math.Max(1, schedule.FulfillmentDays) : 1;
        if (npcDays > 1 || fulfillmentDays > 1) _scheduleDay++;
        var rates = _flowRates;
        for (var i = 0; i < _orderedCities.Length; i++)
        {
            var city = _orderedCities[i];
            // On the first delivery only the days since the start count. Event drain still runs daily.
            var span = npcDays == 1 ? 1 : Due(city, npcDays) ? Math.Min(npcDays, _scheduleDay) : 0;
            rates[i] = (span > 0 || _active.Count > 0 ? FlowRate(city) : 0, span);
        }
        PrepareProduction();
        var noise = _warming ? null : _rules.Noise;
        var cap = noise is null ? 0 : Math.Log(1 + noise.Max);
        var floor = noise is null ? 0 : Math.Log(1 - noise.Max);
        var quiet = _active.Count == 0;
        var logistics = _warming ? null : Roads.Progress;
        var foodGroup = !_warming && _balance.WarCycle is { Auto: true } ? FoodGroup : null;
        void Import(Stockpile pile, double units)
        {
            logistics?.Import(pile.City, units);
            if (pile.IsPool && pile.Class == foodGroup && units > 0 && double.IsFinite(units))
                _npcFood[pile.Realm] = _npcFood.GetValueOrDefault(pile.Realm).Add(units);
        }
        foreach (var s in _dailyPiles ??= AllPiles().ToArray())
        {
            // Noise is independent of the stock update. Keep exactly one draw per pile, even at rest.
            if (noise is { DailySd: > 0 })
                s.Noise = Math.Clamp(s.Noise * (1 - noise.Revert) + noise.DailySd * NextGaussian(), floor, cap);
            var (rate, span) = rates[s.CityIndex];
            var net = s.EffectiveNet;
            var canRest = npcDays == 1 && quiet && !s.Processed && !s.Workshop && s.Used == 0 && s.RecoverDays == 0 && s.EventMult == 1;
            if (canRest && s.Stock == s.RestStock && net == s.RestNet && rate == s.RestRate)
            {
                // Stable stock is not zero traffic: today's delivery can exactly offset consumption.
                if (s.Target > s.Stock) Import(s, (s.Target - s.Stock) * rate);
                continue;
            }
            var flowTarget = s.Processed ? s.Target * (s.Made / s.Daily) : s.Target;
            // Event pull: the stock settles where the price is EventMult × usual (stock fraction m^(−1/e) of its usual level).
            // Usual level = target + net ÷ rate, so the extra daily drain is (1 − f) × (target × rate + net).
            var drain = 0.0;
            if (s.EventMult != 1)
            {
                var f = Math.Pow(s.EventMult, -1.0 / s.Elasticity);
                drain = (1 - f) * Math.Max(0, flowTarget * rate + net);
            }
            // The daily change is (usual level − stock) × rate; after an event it runs at a random speed (RecoverMult)
            // so the price takes 1–2 months on average to come back (user decision 2026-12-04).
            // The week has one delivery. Estimate the mean pre-flow stock from today's net local change,
            // rather than charging the final day's accumulated shortfall for all seven days.
            var flow = span switch {
                0 => 0,
                1 => (flowTarget - s.Stock) * rate,
                _ => (flowTarget - s.Stock + (span - 1) * (net - s.Used) / 2) * rate * span
            };
            if (s.Workshop && flow > 0 && _balance.WorkshopNpcSupply is { } supply)
                flow = WorkshopInflow(s, supply, flow, span);
            var delta = net - drain + flow;
            if (flow > 0) Import(s, s.RecoverDays > 0 ? flow * s.RecoverMult : flow);
            if (s.RecoverDays > 0) { delta *= s.RecoverMult; s.RecoverDays--; }
            var next = Math.Max(s.Workshop || s.Processed || s.Used > 0 ? 0 : 1.0, s.Stock + delta - s.Used);
            if (canRest && next == s.Stock) (s.RestStock, s.RestNet, s.RestRate) = (next, net, rate);
            s.Stock = next;
        }
        if (!_warming)
        {
            if (foodGroup != null) CreditNpcFood();
            AdvanceWars();
            RollEvents();
        }
        if (!_warming && fulfillmentDays == 1) GrowCities();
        var days = _balance.Population.FulfillmentEmaDays;
        foreach (var city in _balance.Cities.Keys)
        {
            if (!Due(city, fulfillmentDays)) continue;
            var now = FulfillmentNow(city);
            // Hold the current sample over the interval; daily mode keeps the exact original division.
            if (!_fulfillment.TryGetValue(city, out var f)) _fulfillment[city] = now;
            else if (fulfillmentDays == 1) _fulfillment[city] = f + (now - f) / days;
            else _fulfillment[city] = f + (now - f) * (1 - Math.Pow(1 - 1.0 / days, Math.Min(_scheduleDay, fulfillmentDays)));
        }
        if (fulfillmentDays > 1) GrowCities(stagger: true);
        // Compare today's rebuilt demand, once per shared day. Do not age a new pair on its start day.
        if (!_warming && _balance.WarCycle is { Auto: true }) StartReadyWars();
    }
}
