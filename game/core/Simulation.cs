namespace Muyeok.Core;

public enum TradeFailure { None, InTransit, NoListing, NoStock, NoSpace, NoCash, NoCargo, Expired, Loss }

public readonly record struct TradeQuote(int Units, decimal Total, TradeFailure Failure)
{
    public bool Allowed => Units > 0;
    public decimal Average => Units == 0 ? 0 : Total / Units;
}

public sealed record MarketMemory(int Day, IReadOnlyDictionary<string, double> Prices);

public sealed class Simulation
{
    private sealed record Lot(string Good, string Origin, int Day, decimal Cost);
    private readonly List<Lot> _cargo = new();
    private double _timeDays;
    private double _arrivalDay;
    private readonly Dictionary<string, MarketMemory> _memory = new();
    private readonly HashSet<string> _foodClasses;

    public Simulation(Balance rules, string startCity)
    {
        if (!rules.Cities.ContainsKey(startCity)) throw new ArgumentException("Unknown starting city", nameof(startCity));
        Rules = rules;
        _foodClasses = new(rules.FoodRule.Classes, StringComparer.Ordinal);
        Market = new Market(rules);
        CityId = startCity;
        Cash = rules.Player.StartingCash;
        RememberCity();
    }

    public Balance Rules { get; }
    public Market Market { get; }
    public string CityId { get; private set; }
    public string? Destination { get; private set; }
    public int TravelDaysLeft { get; private set; }
    public int Day { get; private set; }
    public decimal Cash { get; private set; }
    public int CargoCount => _cargo.Count;
    public IReadOnlyDictionary<string, MarketMemory> LastSeen => _memory;

    public IEnumerable<(string City, int Days)> Connections() => Rules.Routes
        .Where(r => r.A == CityId || r.B == CityId)
        .Select(r => (r.A == CityId ? r.B : r.A, r.Days));

    public bool BeginTravel(string city)
    {
        if (Destination is not null) return false;
        var days = Connections().Where(r => r.City == city).Select(r => r.Days).FirstOrDefault();
        if (days <= 0) return false;
        RememberCity();
        Destination = city;
        _arrivalDay = _timeDays + days;
        TravelDaysLeft = days;
        return true;
    }

    public void AdvanceDay() => AdvanceTime(1);

    public bool AdvanceTime(double days)
    {
        _timeDays += days;
        var previousDay = Day;
        var previousTravelDays = TravelDaysLeft;
        while (Day < (int)_timeDays)
        {
            Market.AdvanceDay();
            Day++;
        }
        if (Destination is not null)
        {
            TravelDaysLeft = Math.Max(0, (int)Math.Ceiling(_arrivalDay - _timeDays));
            if (TravelDaysLeft == 0)
            {
                CityId = Destination;
                Destination = null;
            }
        }
        var changed = previousDay != Day || previousTravelDays != TravelDaysLeft;
        if (changed && Destination is null) RememberCity();
        return changed;
    }

    private void RememberCity() => _memory[CityId] = new MarketMemory(Day, Rules.Goods.Keys
        .Where(g => Market.HasListing(CityId, g)).ToDictionary(g => g, g => Market.Price(CityId, g)));

    public int Quantity(string good) => _cargo.Count(lot => lot.Good == good);
    public decimal AverageCost(string good) => _cargo.Where(lot => lot.Good == good)
        .Select(lot => lot.Cost).DefaultIfEmpty().Average();

    private int? Remaining(Lot lot) => Rules.Goods[lot.Good].ShelfLifeDays is int lifetime
        ? Math.Max(0, lifetime - (Day - lot.Day)) : null;

    public int? DaysLeft(string good) => _cargo.Where(lot => lot.Good == good)
        .Select(Remaining).DefaultIfEmpty().Min();
    public int? FreshDaysLeft(string good) => _cargo.Where(lot => lot.Good == good)
        .Select(Remaining).Where(days => days > 0).Min();
    public int ExpiredCount(string good) => _cargo.Count(lot => lot.Good == good && Remaining(lot) == 0);

    // Zero requests the maximum executable amount. Positive quantities are all-or-nothing.
    public TradeQuote Quote(string good, bool buy, int units) => Plan(good, buy, units, out _);

    public TradeQuote Trade(string good, bool buy, int units)
    {
        var quote = Plan(good, buy, units, out var fills);
        if (!quote.Allowed) return quote;
        if (buy)
        {
            Market.RemoveStock(CityId, good, quote.Units);
            _cargo.AddRange(fills);
            Cash -= quote.Total;
        }
        else
        {
            Market.AddStock(CityId, good, quote.Units);
            foreach (var lot in fills) _cargo.Remove(lot);
            Cash += quote.Total;
        }
        RememberCity();
        return quote;
    }

    private TradeQuote Plan(string good, bool buy, int units, out List<Lot> fills)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(units);
        fills = new();
        if (Destination is not null) return new(0, 0, TradeFailure.InTransit);
        if (!Market.HasListing(CityId, good)) return new(0, 0, TradeFailure.NoListing);

        var stock = Market.Stock(CityId, good);
        var remainingLots = buy ? null : _cargo.Where(lot => lot.Good == good).ToList();
        var food = _foodClasses.Contains(Rules.Goods[good].Class);
        var total = 0m;
        var failure = TradeFailure.None;
        while (units == 0 || fills.Count < units)
        {
            // Quote each unit against its resulting stock, including the prior fills.
            var nextStock = stock + (buy ? -1 : 1);
            var price = (decimal)Market.PriceAt(CityId, good, nextStock);
            Lot lot;
            if (buy)
            {
                if (nextStock < 0) { failure = TradeFailure.NoStock; break; }
                if (CargoCount + fills.Count >= Rules.Player.CargoCapacity) { failure = TradeFailure.NoSpace; break; }
                if (total + price > Cash) { failure = TradeFailure.NoCash; break; }
                lot = new Lot(good, CityId, Day, price);
            }
            else
            {
                if (remainingLots!.Count == 0) { failure = TradeFailure.NoCargo; break; }
                // Lots are appended in purchase order. Skip expired or loss-making lots.
                var index = remainingLots.FindIndex(l => Remaining(l) != 0 &&
                    (!food || l.Origin == CityId || price >= l.Cost));
                if (index < 0)
                {
                    failure = remainingLots.Any(l => Remaining(l) != 0) ? TradeFailure.Loss : TradeFailure.Expired;
                    break;
                }
                lot = remainingLots[index];
                remainingLots.RemoveAt(index);
            }
            fills.Add(lot);
            total += price;
            stock = nextStock;
        }
        if (fills.Count == 0 || (units > 0 && fills.Count != units)) return new(0, 0, failure);
        return new(fills.Count, total, TradeFailure.None);
    }
}
