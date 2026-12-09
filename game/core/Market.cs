namespace Muyeok.Core;

public sealed class Market
{
    private sealed class Listing(string city, double prod, double cons, double target, double basePrice, double elasticity)
    {
        public readonly string City = city;
        public readonly double Prod = prod;
        public readonly double Cons = cons;
        public double Stock = target;
        public readonly double Target = target;
        public readonly double NetProduction = prod - cons;
        public readonly double BasePrice = basePrice;
        public readonly double Elasticity = elasticity;
    }

    private readonly Balance _balance;
    private readonly PriceRules _rules;
    private readonly Dictionary<(string City, string Good), Listing> _listings = new();
    // Goods a city does not request: sell-only, cheaper (user decision 2026-12-04).
    private readonly Dictionary<(string City, string Good), Listing> _side = new();
    private readonly Dictionary<string, double> _fulfillment = new();
    private readonly Dictionary<(string, string), string> _roadState = new();
    private readonly Dictionary<string, string> _warState = new();

    public Market(Balance balance)
    {
        _balance = balance;
        _rules = balance.PriceModel;
        var pop = balance.Population;
        foreach (var (cityId, city) in balance.Cities)
        {
            // Market size follows population (user decision 2026-12-04): per-capita weights × market population.
            // Production, consumption and target scale together, so stable prices do not depend on size.
            var scale = pop.Scale(city.Pop);
            var demand = pop.DemandWeights(city);
            foreach (var (goodId, good) in balance.Goods)
            {
                var prod = city.Prod.GetValueOrDefault(goodId) * scale;
                var cons = demand.GetValueOrDefault(goodId) * scale;
                if (prod != 0 || cons != 0)
                    _listings.Add((cityId, goodId), new Listing(cityId, prod, cons, _rules.TargetDays * Math.Max(prod, cons),
                        good.Base, _rules.ForClass(good.Class)));
                else
                {
                    var latent = pop.Unrequested.LatentWeight * scale;
                    _side.Add((cityId, goodId), new Listing(cityId, 0, latent, _rules.TargetDays * latent,
                        good.Base * pop.Unrequested.PriceMult, _rules.ForClass(good.Class)));
                }
            }
        }
        for (var day = 0; day < _rules.WarmupDays; day++)
            AdvanceDay();
    }

    public int Count => _listings.Count;
    public bool HasListing(string city, string good) => _listings.ContainsKey((city, good));
    /// <summary>True when the city does not request the good but will still buy it from traders, cheaper.</summary>
    public bool IsSellOnly(string city, string good) => _side.ContainsKey((city, good));
    public double Stock(string city, string good) => Find(city, good).Stock;
    /// <summary>A city only sells what it produces; goods brought in are used up by the city (user decision 2026-12-04).</summary>
    public bool CanBuy(string city, string good) => _listings.TryGetValue((city, good), out var l) && l.Prod > 0;
    public IEnumerable<string> Requested(string city) =>
        _listings.Where(p => p.Key.City == city && p.Value.Cons > 0).Select(p => p.Key.Good);
    public double DailyProduction(string city, string good) => _listings.TryGetValue((city, good), out var l) ? l.Prod : 0;
    public double DailyConsumption(string city, string good) => Find(city, good).Cons;

    private Listing Find(string city, string good) =>
        _listings.TryGetValue((city, good), out var l) ? l : _side[(city, good)];

    /// <summary>Requested-goods fulfillment today: consumption-weighted min(1, stock ÷ target). Local production fills itself.</summary>
    public double FulfillmentNow(string city)
    {
        double sum = 0, weight = 0;
        foreach (var l in _listings.Values.Where(l => l.City == city && l.Cons > 0))
        {
            sum += l.Cons * Math.Min(1.0, l.Stock / l.Target);
            weight += l.Cons;
        }
        return weight == 0 ? 1.0 : sum / weight;
    }

    /// <summary>30-day moving average of fulfillment (growth uses this from P2).</summary>
    public double Fulfillment(string city) => _fulfillment.TryGetValue(city, out var f) ? f : FulfillmentNow(city);

    public void RemoveStock(string city, string good, int units)
    {
        var listing = _listings[(city, good)];   // sell-only goods cannot be bought
        if (units <= 0 || units > listing.Stock)
            throw new ArgumentOutOfRangeException(nameof(units));
        listing.Stock -= units;
    }

    internal void AddStock(string city, string good, int units) => Find(city, good).Stock += units;

    public double Price(string city, string good) => PriceAt(city, good, Stock(city, good));

    internal double PriceAt(string city, string good, double stock)
    {
        var listing = Find(city, good);
        var ratio = Math.Pow(listing.Target / Math.Max(stock, 1.0), listing.Elasticity);
        return listing.BasePrice * Math.Clamp(ratio, _rules.MinRatio, _rules.MaxRatio);
    }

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

    public Dictionary<string, double> ExportStock() =>
        _listings.Concat(_side).ToDictionary(p => $"{p.Key.City}|{p.Key.Good}", p => p.Value.Stock);

    public Dictionary<string, double> ExportFulfillment() => new(_fulfillment);

    public void ImportFulfillment(Dictionary<string, double>? state)
    {
        if (state is null) return;
        foreach (var (k, v) in state) _fulfillment[k] = v;
    }

    public void ImportStock(Dictionary<string, double> stock)
    {
        foreach (var (key, value) in stock)
        {
            var parts = key.Split('|');
            if (_listings.TryGetValue((parts[0], parts[1]), out var listing) || _side.TryGetValue((parts[0], parts[1]), out listing))
                listing.Stock = value;
        }
    }

    public void AdvanceDay()
    {
        var rates = _balance.Cities.Keys.ToDictionary(c => c, FlowRate);
        foreach (var listing in _listings.Values.Concat(_side.Values))
            listing.Stock = Math.Max(1.0, listing.Stock + listing.NetProduction
                + (listing.Target - listing.Stock) * rates[listing.City]);
        var days = _balance.Population.FulfillmentEmaDays;
        foreach (var city in _balance.Cities.Keys)
        {
            var now = FulfillmentNow(city);
            _fulfillment[city] = _fulfillment.TryGetValue(city, out var f) ? f + (now - f) / days : now;
        }
    }
}
