namespace Muyeok.Core;

public enum TradeFailure { None, InTransit, NoListing, NoStock, NoSpace, NoCash, NoCargo, Expired, Loss, Bankrupt }
public enum PurchaseFailure { None, InTransit, NoFacility, NegativeCash, NoCash, NoHorses, HorseLimit, NothingToUpgrade, Owned, Bankrupt }

public readonly record struct TradeQuote(int Units, decimal Total, TradeFailure Failure)
{
    public bool Allowed => Units > 0;
    public decimal Average => Units == 0 ? 0 : Total / Units;
}

public sealed record MarketMemory(int Day, IReadOnlyDictionary<string, double> Prices);
public sealed record SimEvent(string Kind, string City, int Units, decimal Amount);
public sealed record Offer(string Kind, string Id, string Label, decimal Price, PurchaseFailure Failure)
{
    public bool Allowed => Failure == PurchaseFailure.None;
}

public sealed class Simulation
{
    private sealed record Lot(string Good, string Origin, int Day, decimal Cost);
    private readonly List<Lot> _cargo = new();
    private double _timeDays;
    private readonly RoutePlanner _routes;
    private double _journeyPos;     // road-days travelled along the active plan
    private int _legIndex;
    private double _legEndOffset;   // road-days from plan start to the end of the current leg
    private readonly Dictionary<string, MarketMemory> _memory = new();
    private readonly HashSet<string> _foodClasses;
    private readonly List<string> _horses = new();
    private int _foodPortion;       // consumption counted in 1/30 of a food unit
    private int _positiveStreak;
    private readonly List<SimEvent> _events = new();

    public Simulation(Balance rules, string startCity)
    {
        if (!rules.Cities.ContainsKey(startCity)) throw new ArgumentException("Unknown starting city", nameof(startCity));
        Rules = rules;
        _routes = new RoutePlanner(rules);
        _foodClasses = new(rules.FoodRule.Classes, StringComparer.Ordinal);
        Market = new Market(rules);
        CityId = startCity;
        Cash = rules.Player.StartingCash;
        var party = rules.Player.StartParty ?? new StartParty(new[] { "normal" }, "pack");
        _horses.AddRange(party.Horses);
        VehicleId = party.Vehicle;
        RememberCity();
    }

    public Balance Rules { get; }
    public Market Market { get; }
    public string CityId { get; private set; }
    public TravelPlan? ActiveJourney { get; private set; }
    public string? Destination => ActiveJourney?.Destination;
    public int LegIndex => _legIndex;
    public double LegDaysElapsed => ActiveJourney is { } journey
        ? Math.Clamp(journey.Legs[_legIndex].Days - (_legEndOffset - _journeyPos), 0, journey.Legs[_legIndex].Days) : 0;
    /// <summary>Remaining road-days on the plan (not adjusted for speed).</summary>
    public double RemainingDays => ActiveJourney is { } active ? Math.Max(0, active.TotalDays - _journeyPos) : 0;
    public int TravelDaysLeft { get; private set; }
    public int Day { get; private set; }
    public decimal Cash { get; private set; }
    public int CargoCount => _cargo.Count;
    public IReadOnlyDictionary<string, MarketMemory> LastSeen => _memory;

    // ── party, supply, finance ─────────────────────────────────────────────
    public string VehicleId { get; private set; }
    public Vehicle CurrentVehicle => Rules.Transport.Vehicles[VehicleId];
    public IReadOnlyList<string> Horses => _horses;
    public int People => 1 + CurrentVehicle.Drivers;
    public bool Hungry { get; private set; }
    public int HungerDebt { get; private set; }
    public int NegativeDays { get; private set; }
    public bool Bankrupt { get; private set; }
    public Dictionary<string, double> SkillXp { get; } = new();
    public Dictionary<string, double> Invest { get; } = new();
    public Dictionary<string, double> FoodGauge { get; } = new();

    private IEnumerable<string> DraftHorses => _horses.OrderBy(h => Rules.Transport.Breeds[h].Pack).Take(CurrentVehicle.Horses);
    private IEnumerable<string> PackHorses => _horses.OrderBy(h => Rules.Transport.Breeds[h].Pack).Skip(CurrentVehicle.Horses);

    public int Capacity => Rules.Player.CargoCapacity
        ?? CurrentVehicle.Cargo + PackHorses.Sum(h => Rules.Transport.Breeds[h].Pack);
    public int FoodPerMonth => People * Rules.Supply.PerPersonMonth + _horses.Count * Rules.Supply.PerHorseMonth;
    public decimal UpkeepPerMonth => _horses.Sum(h => Rules.Transport.Breeds[h].UpkeepMonth) + CurrentVehicle.UpkeepMonth;
    public int FoodCarried => _cargo.Count(lot => IsFood(lot.Good) && Remaining(lot) != 0);
    public decimal MonthlyInterestRate => Math.Min(Rules.Finance.InterestMonthlyBase
        + Rules.Finance.InterestStep * (NegativeDays / Rules.Time.GameDaysPerMonth), Rules.Finance.InterestMax);
    private bool AllowMountain => CurrentVehicle.Mountain > 0;
    private bool IsFood(string good) => _foodClasses.Contains(Rules.Goods[good].Class);

    public IReadOnlyList<SimEvent> DrainEvents()
    {
        var copy = _events.ToList();
        _events.Clear();
        return copy;
    }

    // ── routes ─────────────────────────────────────────────────────────────
    public IEnumerable<(string City, int Days)> Connections() => _routes.Direct(CityId, AllowMountain)
        .Select(leg => (leg.B, leg.Days));

    public Journey? FindRoute(string destination) => _routes.Find(CityId, destination, AllowMountain);

    public bool BeginTravel(string city) => StartJourney(FindRoute(city));

    public bool BeginDirectTravel(string city)
    {
        var leg = _routes.Direct(CityId, AllowMountain).FirstOrDefault(r => r.B == city);
        return leg is not null && StartJourney(new Journey(Array.AsReadOnly(new[] { leg })));
    }

    private bool StartJourney(Journey? journey)
    {
        if (Bankrupt || ActiveJourney is not null || journey is null) return false;
        RememberCity();
        SetPlan(new TravelPlan(Array.AsReadOnly(journey.Legs.Select(leg => new TravelLeg(leg)).ToArray())));
        return true;
    }

    public TravelPlan? PreviewReroute(string city)
    {
        if (ActiveJourney is not { } active) return null;
        var leg = active.Legs[_legIndex];
        // Distance from A in road-days is p × road duration, including any earlier reroute.
        var fromA = leg.StartOffset + LegDaysElapsed;
        var goingForward = Via(new TravelLeg(leg.Road, fromA), city);
        var goingBack = Via(new TravelLeg(new Route(leg.B, leg.A, leg.Road.Days), leg.Road.Days - fromA), city);
        return goingForward is not null && (goingBack is null || goingForward.TotalDays <= goingBack.TotalDays)
            ? goingForward : goingBack;
    }

    private TravelPlan? Via(TravelLeg first, string city)
    {
        if (first.B == city) return new TravelPlan(Array.AsReadOnly(new[] { first }));
        var rest = _routes.Find(first.B, city, AllowMountain);
        if (rest is null) return null;
        return new TravelPlan(Array.AsReadOnly(rest.Legs.Select(leg => new TravelLeg(leg)).Prepend(first).ToArray()));
    }

    public bool ChangeDestination(string city)
    {
        if (Bankrupt || city == Destination || PreviewReroute(city) is not { } plan) return false;
        SetPlan(plan);
        AdvanceTime(0); // If the traveler is already at the new endpoint, arrive now.
        return true;
    }

    private void SetPlan(TravelPlan journey)
    {
        ActiveJourney = journey;
        _journeyPos = 0;
        _legIndex = 0;
        _legEndOffset = journey.Legs[0].Days;
        UpdateTravelDaysLeft();
    }

    /// <summary>Road-days covered per world day on the current leg.</summary>
    public double TravelRate
    {
        get
        {
            var rate = CurrentVehicle.Speed;
            if (ActiveJourney is { } j && _routes.IsMountain(j.Legs[_legIndex].Road)) rate *= CurrentVehicle.Mountain;
            if (Hungry) rate *= Rules.Supply.StarveSpeedMult;
            return rate;
        }
    }

    private void UpdateTravelDaysLeft()
    {
        var rate = TravelRate;
        TravelDaysLeft = ActiveJourney is null || rate <= 0 ? 0 : (int)Math.Ceiling(RemainingDays / rate - 1e-9);
    }

    // ── time ───────────────────────────────────────────────────────────────
    public void AdvanceDay() => AdvanceTime(1);

    public bool AdvanceTime(double days)
    {
        if (Bankrupt) return false;
        var target = _timeDays + days;
        var previousDay = Day;
        var previousTravelDays = TravelDaysLeft;
        var passedCity = false;
        // Interleave market ticks and waypoints; an exact tie runs the day tick first.
        while (!Bankrupt)
        {
            var nextDay = Day + 1;
            var rate = TravelRate;
            var waypoint = ActiveJourney is null || rate <= 0
                ? double.PositiveInfinity
                : _timeDays + Math.Max(0, _legEndOffset - _journeyPos) / rate;
            var next = Math.Min(nextDay, waypoint);
            if (next > target)
            {
                Move(target - _timeDays, rate);
                _timeDays = target;
                break;
            }
            Move(next - _timeDays, rate);
            _timeDays = next;
            if (nextDay <= waypoint)
                DayTick(nextDay);
            else if (ActiveJourney is { } journey)
            {
                _journeyPos = _legEndOffset;
                var city = journey.Legs[_legIndex].B;
                Remember(city);
                passedCity = true;
                if (HungerDebt > 0) ForcedFood(city);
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
        UpdateTravelDaysLeft();
        return passedCity || previousDay != Day || previousTravelDays != TravelDaysLeft;
    }

    private void Move(double dt, double rate)
    {
        if (ActiveJourney is not null && dt > 0) _journeyPos = Math.Min(_legEndOffset, _journeyPos + dt * rate);
    }

    private void DayTick(int nextDay)
    {
        Market.AdvanceDay();
        Day = nextDay;
        Cash -= UpkeepPerMonth / Rules.Time.GameDaysPerMonth;
        ConsumeFood();
        ApplyFinance();
        if (ActiveJourney is null) RememberCity();
    }

    // ── supply ─────────────────────────────────────────────────────────────
    private void ConsumeFood()
    {
        _foodPortion += FoodPerMonth;
        while (_foodPortion >= Rules.Time.GameDaysPerMonth)
        {
            _foodPortion -= Rules.Time.GameDaysPerMonth;
            var lot = _cargo.Where(l => IsFood(l.Good) && Remaining(l) != 0)
                .OrderBy(l => Remaining(l) ?? int.MaxValue).ThenBy(l => l.Day).FirstOrDefault();
            if (lot is not null) { _cargo.Remove(lot); continue; }
            HungerDebt++;
            Hungry = true;
            if (ActiveJourney is null) ForcedFood(CityId);
            if (Hungry) _events.Add(new SimEvent("hungry", ActiveJourney is null ? CityId : "", 1, 0));
        }
    }

    /// <summary>Buy the hunger debt in grain at any price (allowed while negative).</summary>
    private void ForcedFood(string city)
    {
        var good = Rules.Supply.ForcedFoodGood;
        if (HungerDebt == 0) return;
        if (!Market.HasListing(city, good))
        {
            // No grain market: eat at the inn for base grain price × inn multiplier (user decision 2026-12-04).
            var units = HungerDebt;
            var cost = (decimal)Rules.Goods[good].Base * Rules.Supply.InnMultiplier * units;
            Cash -= cost;
            HungerDebt = 0;
            Hungry = false;
            _events.Add(new SimEvent("inn_food", city, units, cost));
            return;
        }
        var bought = 0;
        var total = 0m;
        while (HungerDebt > 0 && Market.Stock(city, good) >= 1)
        {
            var price = (decimal)Market.PriceAt(city, good, Market.Stock(city, good) - 1);
            Market.RemoveStock(city, good, 1);
            Cash -= price;
            total += price;
            bought++;
            HungerDebt--;
        }
        if (HungerDebt == 0) Hungry = false;
        if (bought > 0) _events.Add(new SimEvent("forced_food", city, bought, total));
    }

    // ── finance ────────────────────────────────────────────────────────────
    private void ApplyFinance()
    {
        var f = Rules.Finance;
        if (Cash < 0)
        {
            Cash += Cash * MonthlyInterestRate / Rules.Time.GameDaysPerMonth;
            NegativeDays++;
            _positiveStreak = 0;
            if (NegativeDays >= f.BankruptcyNegativeDays)
            {
                Bankrupt = true;
                _events.Add(new SimEvent("bankrupt", CityId, 0, Cash));
            }
        }
        else if (NegativeDays > 0 && ++_positiveStreak >= f.ResetPositiveDays)
        {
            NegativeDays = 0;
            _positiveStreak = 0;
        }
    }

    // ── purchases (not allowed while cash is negative) ─────────────────────
    public IReadOnlyList<Offer> Offers()
    {
        var offers = new List<Offer>();
        var t = Rules.Transport;
        if (Rules.HasFacility(CityId, "horse"))
            offers.Add(MakeOffer("horse", "normal", $"{t.Breeds["normal"].Name} 구입", t.Breeds["normal"].Price ?? 0));
        if (Rules.HasFacility(CityId, "breeding") && UpgradeCandidate() is { } h && t.Breeds[h].Next is { } next)
            offers.Add(MakeOffer("upgrade", next, $"{t.Breeds[h].Name} → {t.Breeds[next].Name}", t.Breeds[next].UpgradePrice ?? 0));
        foreach (var (id, v) in t.Vehicles)
            if (id != "pack" && Rules.HasFacility(CityId, id))
                offers.Add(MakeOffer("vehicle", id, $"{v.Name} 구입 (적재 {v.Cargo}, 말 {v.Horses})", VehicleCost(id)));
        return offers;
    }

    private decimal VehicleCost(string id) =>
        Rules.Transport.Vehicles[id].Price - CurrentVehicle.Price * Rules.Transport.VehicleResale;

    private string? UpgradeCandidate() => _horses.Where(h => Rules.Transport.Breeds[h].Next is not null)
        .OrderBy(h => Rules.Transport.Breeds[h].Pack).FirstOrDefault();

    private Offer MakeOffer(string kind, string id, string label, decimal price) =>
        new(kind, id, label, price, CheckPurchase(kind, id, price));

    private PurchaseFailure CheckPurchase(string kind, string id, decimal price)
    {
        if (Bankrupt) return PurchaseFailure.Bankrupt;
        if (ActiveJourney is not null) return PurchaseFailure.InTransit;
        if (Cash < 0) return PurchaseFailure.NegativeCash;
        if (kind == "vehicle")
        {
            if (id == VehicleId) return PurchaseFailure.Owned;
            if (_horses.Count < Rules.Transport.Vehicles[id].Horses) return PurchaseFailure.NoHorses;
        }
        if (kind == "horse" && _horses.Count >= Rules.Transport.MaxHorses) return PurchaseFailure.HorseLimit;
        if (kind == "upgrade" && UpgradeCandidate() is null) return PurchaseFailure.NothingToUpgrade;
        if (Cash - price < 0) return PurchaseFailure.NoCash;
        return PurchaseFailure.None;
    }

    public PurchaseFailure Purchase(string kind, string id)
    {
        var offer = Offers().FirstOrDefault(o => o.Kind == kind && o.Id == id);
        if (offer is null) return ActiveJourney is not null ? PurchaseFailure.InTransit : PurchaseFailure.NoFacility;
        if (!offer.Allowed) return offer.Failure;
        Cash -= offer.Price;
        switch (kind)
        {
            case "horse": _horses.Add(id); break;
            case "upgrade": _horses[_horses.IndexOf(UpgradeCandidate()!)] = id; break;
            case "vehicle": VehicleId = id; break;
        }
        return PurchaseFailure.None;
    }

    // ── market memory and cargo ────────────────────────────────────────────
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

    // ── trade ──────────────────────────────────────────────────────────────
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
            if (IsFood(good)) FoodGauge[CityId] = Math.Max(0, FoodGauge.GetValueOrDefault(CityId) - quote.Units);
        }
        else
        {
            Market.AddStock(CityId, good, quote.Units);
            foreach (var lot in fills)
            {
                _cargo.Remove(lot);
                RecordMerit(lot);
            }
            Cash += quote.Total;
        }
        RememberCity();
        return quote;
    }

    /// <summary>Merit only from selling goods carried from another city (Fable fix A(2)).</summary>
    private void RecordMerit(Lot lot)
    {
        var m = Rules.Merit;
        var days = lot.Origin == CityId ? 0 : _routes.Find(lot.Origin, CityId)?.TotalDays ?? 0;
        var merit = Rules.Goods[lot.Good].Base * Math.Clamp(days / m.RefDays, 0, m.DistCap);
        if (merit <= 0) return;
        var cls = Rules.Goods[lot.Good].Class;
        SkillXp[cls] = SkillXp.GetValueOrDefault(cls) + merit;
        Invest[CityId] = Invest.GetValueOrDefault(CityId) + merit * m.InvestSplit.SellCity;
        Invest[lot.Origin] = Invest.GetValueOrDefault(lot.Origin) + merit * m.InvestSplit.OriginCity;
        if (IsFood(lot.Good)) FoodGauge[CityId] = FoodGauge.GetValueOrDefault(CityId) + 1;
    }

    private TradeQuote Plan(string good, bool buy, int units, out List<Lot> fills)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(units);
        fills = new();
        if (Bankrupt) return new(0, 0, TradeFailure.Bankrupt);
        if (Destination is not null) return new(0, 0, TradeFailure.InTransit);
        if (!Market.HasListing(CityId, good)) return new(0, 0, TradeFailure.NoListing);

        var stock = Market.Stock(CityId, good);
        var remainingLots = buy ? null : _cargo.Where(lot => lot.Good == good).ToList();
        var food = IsFood(good);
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
                // Goods may be bought on credit without limit (cash may go negative).
                if (nextStock < 0) { failure = TradeFailure.NoStock; break; }
                if (CargoCount + fills.Count >= Capacity) { failure = TradeFailure.NoSpace; break; }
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
