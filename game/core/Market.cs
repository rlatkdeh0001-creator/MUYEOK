namespace Muyeok.Core;

public sealed class Market
{
    private sealed class Listing(int prod, int cons, double target, double basePrice, double elasticity)
    {
        public double Stock = target;
        public readonly double Target = target;
        public readonly double NetProduction = prod - cons;
        public readonly double BasePrice = basePrice;
        public readonly double Elasticity = elasticity;
    }

    private readonly PriceRules _rules;
    private readonly Dictionary<(string City, string Good), Listing> _listings = new();

    public Market(Balance balance)
    {
        _rules = balance.PriceModel;
        foreach (var (cityId, city) in balance.Cities)
        foreach (var (goodId, good) in balance.Goods)
        {
            var prod = city.Prod.GetValueOrDefault(goodId);
            var cons = city.Cons.GetValueOrDefault(goodId);
            if (prod != 0 || cons != 0)
                _listings.Add((cityId, goodId), new Listing(prod, cons, _rules.TargetDays * Math.Max(prod, cons),
                    good.Base, _rules.ForClass(good.Class)));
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

    public void AdvanceDay()
    {
        foreach (var listing in _listings.Values)
            listing.Stock = Math.Max(1.0, listing.Stock + listing.NetProduction
                + (listing.Target - listing.Stock) * _rules.BackgroundTradeRate);
    }
}
