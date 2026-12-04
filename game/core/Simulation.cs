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
    private readonly RoutePlanner _routes;
    private double _journeyStart;
    private int _legIndex;
    private double _legEndOffset;
    private readonly Dictionary<string, MarketMemory> _memory = new();
    private readonly HashSet<string> _foodClasses;

    public Simulation(Balance rules, string startCity)
    {
        if (!rules.Cities.ContainsKey(startCity)) throw new ArgumentException("Unknown starting city", nameof(startCity));
        Rules = rules;
        _routes = new RoutePlanner(rules);
        _foodClasses = new(rules.FoodRule.Classes, StringComparer.Ordinal);
        Market = new Market(rules);
        CityId = startCity;
        Cash = rules.Player.StartingCash;
        RememberCity();
    }

    public Balance Rules { get; }
    public Market Market { get; }
    public string CityId { get; private set; }
    public TravelPlan? ActiveJourney { get; private set; }
    public string? Destination => ActiveJourney?.Destination;
    public int LegIndex => _legIndex;
    public double LegDaysElapsed => ActiveJourney is { } journey
        ? Math.Clamp(journey.Legs[_legIndex].Days - (_journeyStart + _legEndOffset - _timeDays), 0, journey.Legs[_legIndex].Days) : 0;
    public double RemainingDays => ActiveJourney is { } active
        ? Math.Max(0, (_journeyStart + active.TotalDays) - _timeDays) : 0;
    public int TravelDaysLeft { get; private set; }
    public int Day { get; private set; }
    public decimal Cash { get; private set; }
    public int CargoCount => _cargo.Count;
    public IReadOnlyDictionary<string, MarketMemory> LastSeen => _memory;

    public IEnumerable<(string City, int Days)> Connections() => _routes.Direct(CityId)
        .Select(leg => (leg.B, leg.Days));

    public Journey? FindRoute(string destination) => _routes.Find(CityId, destination);

    public bool BeginTravel(string city) => StartJourney(FindRoute(city));

    public bool BeginDirectTravel(string city)
    {
        var leg = _routes.Direct(CityId).FirstOrDefault(r => r.B == city);
        return leg is not null && StartJourney(new Journey(Array.AsReadOnly(new[] { leg })));
    }

    private bool StartJourney(Journey? journey)
    {
        if (ActiveJourney is not null || journey is null) return false;
        RememberCity();
        SetPlan(new TravelPlan(Array.AsReadOnly(journey.Legs.Select(leg => new TravelLeg(leg)).ToArray())));
        return true;
    }

    public TravelPlan? PreviewReroute(string city)
    {
        if (ActiveJourney is not { } active) return null;
        var leg = active.Legs[_legIndex];
        // Distance from A in game days is p × road duration, including any earlier reroute.
        var fromA = leg.StartOffset + LegDaysElapsed;
        var goingForward = Via(new TravelLeg(leg.Road, fromA), city);
        var goingBack = Via(new TravelLeg(new Route(leg.B, leg.A, leg.Road.Days), leg.Road.Days - fromA), city);
        return goingForward is not null && (goingBack is null || goingForward.TotalDays <= goingBack.TotalDays)
            ? goingForward : goingBack;
    }

    private TravelPlan? Via(TravelLeg first, string city)
    {
        if (first.B == city) return new TravelPlan(Array.AsReadOnly(new[] { first }));
        var rest = _routes.Find(first.B, city);
        if (rest is null) return null;
        return new TravelPlan(Array.AsReadOnly(rest.Legs.Select(leg => new TravelLeg(leg)).Prepend(first).ToArray()));
    }

    public bool ChangeDestination(string city)
    {
        if (city == Destination || PreviewReroute(city) is not { } plan) return false;
        SetPlan(plan);
        AdvanceTime(0); // If the traveler is already at the new endpoint, arrive now.
        return true;
    }

    private void SetPlan(TravelPlan journey)
    {
        ActiveJourney = journey;
        _journeyStart = _timeDays;
        _legIndex = 0;
        _legEndOffset = journey.Legs[0].Days;
        TravelDaysLeft = (int)Math.Ceiling(journey.TotalDays);
    }

    public void AdvanceDay() => AdvanceTime(1);

    public bool AdvanceTime(double days)
    {
        _timeDays += days;
        var previousDay = Day;
        var previousTravelDays = TravelDaysLeft;
        var passedCity = false;
        // Interleave market ticks and waypoints; an exact tie uses the newly updated market.
        while (true)
        {
            var nextDay = Day + 1;
            var waypoint = ActiveJourney is null ? double.PositiveInfinity : _journeyStart + _legEndOffset;
            if (Math.Min(nextDay, waypoint) > _timeDays) break;
            if (nextDay <= waypoint)
            {
                Market.AdvanceDay();
                Day = nextDay;
                if (ActiveJourney is null) RememberCity();
            }
            else if (ActiveJourney is { } journey)
            {
                var city = journey.Legs[_legIndex].B;
                Remember(city);
                passedCity = true;
                _legIndex++;
                if (_legIndex == journey.Legs.Count)
                {
                    CityId = city;
                    ActiveJourney = null;
                }
                else
                    _legEndOffset += journey.Legs[_legIndex].Days;
            }
        }
        TravelDaysLeft = (int)Math.Ceiling(RemainingDays);
        return passedCity || previousDay != Day || previousTravelDays != TravelDaysLeft;
    }

    private void RememberCity() => Remember(CityId);

    private void Remember(string city) => _memory[city] = new MarketMemory(Day, Rules.Goods.Keys
        .Where(g => Market.HasListing(city, g)).ToDictionary(g => g, g => Market.Price(city, g)));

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
