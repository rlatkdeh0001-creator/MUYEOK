namespace Muyeok.Core;

public sealed class Market
{
    private sealed class Listing(string city, double prod, double cons, double target, double basePrice, double elasticity)
    {
        public readonly string City = city;
        public double Stock = target;
        public readonly double Target = target;
        public readonly double NetProduction = prod - cons;
        public readonly double BasePrice = basePrice;
        public readonly double Elasticity = elasticity;
    }

    private readonly Balance _balance;
    private readonly PriceRules _rules;
    private readonly Dictionary<(string City, string Good), Listing> _listings = new();
    private readonly Dictionary<(string, string), string> _roadState = new();
    private readonly Dictionary<string, string> _warState = new();

    public Market(Balance balance)
    {
        _balance = balance;
        _rules = balance.PriceModel;
        foreach (var (cityId, city) in balance.Cities)
        {
            // Market scale multiplies production, consumption and target together, so stable prices
            // stay the same while the market gets deeper (Fable fix A(3)).
            var scale = balance.MarketScale.For(city.Size);
            foreach (var (goodId, good) in balance.Goods)
            {
                var prod = city.Prod.GetValueOrDefault(goodId) * scale;
                var cons = city.Cons.GetValueOrDefault(goodId) * scale;
                if (prod != 0 || cons != 0)
                    _listings.Add((cityId, goodId), new Listing(cityId, prod, cons, _rules.TargetDays * Math.Max(prod, cons),
                        good.Base, _rules.ForClass(good.Class)));
            }
        }
        for (var day = 0; day < _rules.WarmupDays; day++)
            AdvanceDay();
    }

    public int Count => _listings.Count;
    public bool HasListing(string city, string good) => _listings.ContainsKey((city, good));
    public double Stock(string city, string good) => _listings[(city, good)].Stock;

    public void RemoveStock(string city, string good, int units)
    {
        var listing = _listings[(city, good)];
        if (units <= 0 || units > listing.Stock)
            throw new ArgumentOutOfRangeException(nameof(units));
        listing.Stock -= units;
    }

    internal void AddStock(string city, string good, int units) => _listings[(city, good)].Stock += units;

    public double Price(string city, string good) => PriceAt(city, good, Stock(city, good));

    internal double PriceAt(string city, string good, double stock)
    {
        var listing = _listings[(city, good)];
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
        _listings.ToDictionary(p => $"{p.Key.City}|{p.Key.Good}", p => p.Value.Stock);

    public void ImportStock(Dictionary<string, double> stock)
    {
        foreach (var (key, value) in stock)
        {
            var parts = key.Split('|');
            if (_listings.TryGetValue((parts[0], parts[1]), out var listing)) listing.Stock = value;
        }
    }

    public void AdvanceDay()
    {
        var rates = _balance.Cities.Keys.ToDictionary(c => c, FlowRate);
        foreach (var listing in _listings.Values)
            listing.Stock = Math.Max(1.0, listing.Stock + listing.NetProduction
                + (listing.Target - listing.Stock) * rates[listing.City]);
    }
}
