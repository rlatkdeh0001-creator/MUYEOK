using System.Text.Json.Serialization;

namespace Muyeok.Core;

/// <summary>A rival company as written in the data: who it is, where it starts, how much cash it keeps in hand.</summary>
public sealed record RivalBase(string Id, [property: JsonPropertyName("ko")] string Name, string StartCity, decimal Reserve);

/// <summary>A difficulty level (user decision 2026-12-10: every level grows by the player's rules; the level only
/// changes how well the rival judges). Draft knobs: <see cref="PriceError"/> = how wrong it reads a price,
/// <see cref="ReachLegs"/> = how many roads away it looks for buyers (0 = everywhere), <see cref="Depth"/> = whether
/// it counts on its own lot moving prices, <see cref="Ambition"/> = share of spare cash it puts into the caravan,
/// <see cref="Rob"/> = when it robs a caravan met on the road (user decision 2026-12-10): "never" (easy), "weak_rich" (normal:
/// only a much weaker caravan carrying dear goods) or "calc" (hard: reckons like the player and robs when it is likely
/// to win and it pays).</summary>
public sealed record RivalLevel([property: JsonPropertyName("ko")] string Name, double PriceError, int ReachLegs, bool Depth,
    double Ambition, string Rob = "calc");

/// <summary>One AI company at the chosen difficulty.</summary>
public sealed record RivalRules(string Id, string Name, string StartCity, decimal StartingCash, double PriceError,
    decimal Reserve, double Ambition, int ReachLegs = 0, bool Depth = true, double MemoryFadeDays = 30, int LedgerKeep = 1000,
    string Rob = "calc", bool PlanResupply = false);

/// <summary>
/// A rival company (P2). It is a full <see cref="Simulation"/> on the same market, stables and rules as the player
/// (RIVALS.md: "same rules, same market") and trades like a person (user decision 2026-12-10): it sees the live market
/// only in the city it stands in. Other cities it knows from what it saw there — older news is taken as drifting back
/// to the city's usual price — or, never seen, by their usual prices. Each day in a city: sell what pays → grow the
/// caravan when trips pay for the extra mouths and upkeep → pick the trip with the best expected profit per day (goods
/// already carried count too) → take food for the road → travel. With nothing worth doing here it moves to the city
/// where it expects the best trip. Every coin, trip and fight goes into its <see cref="Books"/>. Encounters are
/// resolved automatically, and it goes bankrupt by the player's rule.
/// </summary>
public sealed class RivalCompany
{
    private ulong _rng;
    private decimal _tripStartCash;
    private int _tripStartDay = -1;
    private string _tripFrom = "";
    private bool _lastTripFull;
    private readonly decimal _grain;
    private readonly Dictionary<string, CargoLine> _cargo = new();
    private readonly List<(string Good, int Units)> _carried = new();
    private readonly List<(string Id, decimal Price, double Ratio)> _horses = new();
    private readonly Dictionary<(string From, bool Mountain), (string City, Journey Route)[]> _destinations = new();
    private readonly Dictionary<(string From, bool Mountain), double> _supplierKm = new();
    private int _revision;
    private int _routeRevision;
    /// <summary>Profit per day of recent trips (moving average), used to decide whether to grow.</summary>
    public double ProfitPerDay { get; private set; }

    internal RivalCompany(RivalRules rules, Simulation sim, ulong seed)
    {
        Data = rules;
        Sim = sim;
        _grain = sim.Rules.Goods.Values.Where(g => sim.Rules.FoodRule.Classes.Contains(g.Class))
            .Select(g => (decimal)g.Base).DefaultIfEmpty(10).Min();
        _buys = new BuySide[sim.Rules.Goods.Count];
        _rng = seed == 0 ? 1 : seed;
        Books = new Ledger(sim.Cash, rules.LedgerKeep, sim.Rules.Time.GameDaysPerMonth);
        sim.CashBook = (kind, city, subject, units, amount) => Books.Book(sim.Day, kind, city, subject, units, amount, sim.Cash);
    }

    public RivalRules Data { get; }
    public string Id => Data.Id;
    public string Name => Data.Name;
    public Simulation Sim { get; }
    public bool Bankrupt => Sim.Bankrupt;
    /// <summary>Everything the company did with its money, its trips and its fights.</summary>
    public Ledger Books { get; private set; }
    internal ulong RngState { get => _rng; set => _rng = value; }

    internal RivalMind Mind
    {
        get => new(_tripStartCash, _tripStartDay, _lastTripFull, ProfitPerDay, _tripFrom);
        set
        {
            _tripStartCash = value.TripStartCash; _tripStartDay = value.TripStartDay; _lastTripFull = value.LastTripFull;
            ProfitPerDay = value.ProfitPerDay; _tripFrom = value.TripFrom ?? "";
        }
    }

    internal LedgerSave BooksSave
    {
        get => Books.Save();
        set => Books = Ledger.Load(value, Data.LedgerKeep, Sim.Rules.Time.GameDaysPerMonth);
    }

    /// <summary>Rough worth: cash + animals + wagons + cargo at cost (for the ranking line).</summary>
    public decimal Worth => Sim.Cash + Sim.Horses.Sum(h => Sim.Rules.Transport.Breeds[h].Price ?? 0) +
        Sim.Wagons * Sim.Rules.Transport.Wagon.Price + Sim.Rules.Goods.Keys.Sum(g => Sim.AverageCost(g) * Sim.Quantity(g));

    private double NextRandom()
    {
        var z = _rng += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    private double Gaussian() => Math.Sqrt(-2.0 * Math.Log(1.0 - NextRandom())) * Math.Cos(2.0 * Math.PI * NextRandom());

    private bool IsFood(string good) => Sim.Rules.FoodRule.Classes.Contains(Sim.Rules.Goods[good].Class);

    /// <summary>One decision step; called once a day after the rival's own day has run.</summary>
    public void Act()
    {
        Books.Roll(Sim.Day, Sim.Cash);
        NoteEvents();
        if (Sim.Bankrupt || Sim.Destination is not null || Sim.PendingEncounter is not null) return;
        SellWhatPays();
        if (_tripStartDay >= 0)
        {
            var days = Math.Max(1, Sim.Day - _tripStartDay);
            var gain = Sim.Cash - _tripStartCash;
            var profit = (double)gain / days;
            ProfitPerDay = ProfitPerDay == 0 ? profit : ProfitPerDay * 0.7 + profit * 0.3;
            Books.Note(Sim.Day, "trip", Sim.CityId, _tripFrom, days, gain, Sim.Cash);
            _tripStartDay = -1;
        }
        Grow();
        var from = Sim.CityId;
        var cash = Sim.Cash;
        if (PlanTrip() || Relocate())
        {
            _tripStartCash = cash;
            _tripStartDay = Sim.Day;
            _tripFrom = from;
            Books.Note(Sim.Day, "depart", from, Sim.Destination ?? "", Sim.TravelDaysLeft, 0, Sim.Cash);
        }
        NoteEvents();
    }

    /// <summary>Meeting a caravan on the road (user decisions 2026-12-10): rob it, offer to share price news, or let it
    /// pass. It robs by its level's rule (<see cref="WouldRob"/>); otherwise it offers to share when it would learn
    /// something and not give more than it learns; otherwise it lets the caravan pass.</summary>
    internal string JudgeMeet(Simulation other, double winChance, double share)
    {
        if (WouldRob(other, winChance, share)) return "rob";
        var learns = Sim.NewsFrom(other);
        return learns > 0 && learns >= other.NewsFrom(Sim) ? "share" : "pass";
    }

    /// <summary>Takes up an offer to share price news when it learns at least as many cities as it gives
    /// (user decision 2026-12-10).</summary>
    internal bool AcceptsShare(Simulation other) => Sim.NewsFrom(other) >= other.NewsFrom(Sim);

    /// <summary>
    /// Whether it robs the other caravan; the level decides (user decision 2026-12-10). Easy never robs. Normal robs only
    /// a caravan that carries dear goods (base price ≥ <see cref="RivalMeetRules.DearBase"/>) and is much weaker (its own
    /// win chance ≥ <see cref="RivalMeetRules.WeakWin"/>). Hard reckons like the player: it must be likely to win
    /// (≥ <see cref="RivalMeetRules.CalcWin"/>) and the goods it expects to take, times its chance to win, must outweigh
    /// what it expects to lose in a lost fight (its own goods and a lost day of trading). Goods are valued at the best
    /// price it expects anywhere, read with the level's price error. It never robs without room to take something.
    /// </summary>
    internal bool WouldRob(Simulation other, double winChance, double share)
    {
        var rules = Sim.Rules.RivalMeet!;
        var picks = Simulation.LootPicks(other, Sim, share);
        if (picks.Count == 0 || Data.Rob == "never") return false;
        if (Data.Rob == "weak_rich") return winChance >= rules.WeakWin && Simulation.DearestBase(other, picks) >= rules.DearBase;
        if (winChance < rules.CalcWin) return false;
        var seen = 1 + Data.PriceError * Gaussian();
        var values = new Dictionary<string, double>(StringComparer.Ordinal);
        double Value(string good)
        {
            if (!values.TryGetValue(good, out var v))
                values[good] = v = Sim.Rules.Cities.Keys.Where(c => Sim.Market.Accepts(c, good))
                    .Select(c => ExpectSell(c, good)).DefaultIfEmpty(0).Max() * seen;
            return v;
        }
        var gain = Simulation.LootValue(other, Sim, share, Value);
        var loss = Simulation.LootValue(Sim, other, share, Value) + Sim.Rules.Encounters.LoseDelayDays * Math.Max(0, ProfitPerDay);
        return gain > 0 && winChance * gain > (1 - winChance) * loss;
    }

    /// <summary>Fights and bankruptcy go into the books (money lines are booked by the simulation itself).</summary>
    private void NoteEvents()
    {
        foreach (var e in Sim.DrainEvents())
            if (e.Kind is "fight_won" or "fight_lost" or "fled" or "bankrupt")
                Books.Note(Sim.Day, e.Kind, e.City, e.Detail, e.Units, 0, Sim.Cash);
    }

    // ── selling ────────────────────────────────────────────────────────────
    /// <summary>Goods carried for trade: everything but half a month of food kept for the road.</summary>
    private List<(string Good, int Units)> TradeGoods(Dictionary<string, CargoLine> cargo)
    {
        var keepFood = (int)Math.Ceiling(Sim.FoodPerMonth * 0.5);
        var list = _carried;
        list.Clear();
        foreach (var good in Sim.Rules.Goods.Keys)
        {
            if (!cargo.TryGetValue(good, out var line)) continue;
            var units = line.Units;
            if (IsFood(good))
            {
                var keep = Math.Min(units, keepFood);
                keepFood -= keep;
                units -= keep;
            }
            if (units > 0) list.Add((good, units));
        }
        return list;
    }

    /// <summary>Sell what fetches at least 97% of its cost here; goods carried over 45 days go anyway. The price only
    /// falls as units go in, so the first and the last unit decide most cases without quoting the whole lot.</summary>
    private void SellWhatPays()
    {
        var cargo = Sim.CargoSummary(_cargo);
        var m = Sim.Market;
        var keep = 1 - Tariff(Sim.CityId);
        foreach (var (good, units) in TradeGoods(cargo))
        {
            if (!m.CanSell(Sim.CityId, good)) continue;
            var line = cargo[good];
            if (Sim.Day - line.FirstDay <= 45)
            {
                var floor = line.Cost / line.Units * 0.97m;
                var stock = m.SellStock(Sim.CityId, good);
                if ((decimal)m.SellPriceAt(Sim.CityId, good, stock + 1) * (decimal)keep < floor) continue;
                if ((decimal)m.SellPriceAt(Sim.CityId, good, stock + units) * (decimal)keep < floor)
                {
                    var quote = Sim.Quote(good, false, units);
                    if (!quote.Allowed || quote.Average < floor) continue;
                }
            }
            Sim.Trade(good, false, units);
        }
    }

    // ── growing the caravan ────────────────────────────────────────────────
    /// <summary>Grow when the last trip filled the caravan and a horse's carry earns well over its food and upkeep,
    /// keeping three months of food and upkeep in hand. Wagons first (no food), then horses with the best carry per
    /// coin. No pace limit: rivals grow by the player's rules (user decision 2026-12-10); the level's ambition is the
    /// share of spare cash it puts in.</summary>
    private void Grow()
    {
        if (!_lastTripFull || Sim.Cash <= Data.Reserve) return;
        var monthDays = (decimal)Sim.Rules.Time.GameDaysPerMonth;
        var grain = _grain;
        var foodPerDay = Sim.FoodPerMonth / monthDays * grain * 1.5m;
        var upkeepPerDay = Sim.UpkeepPerMonth / monthDays;
        var perCapacityDay = (decimal)ProfitPerDay / Math.Max(1, Sim.Capacity);
        var keep = Data.Reserve + (foodPerDay + upkeepPerDay) * 90;
        var budget = (Sim.Cash - keep) * (decimal)Data.Ambition;
        if (budget <= 0 || perCapacityDay <= 0) return;
        var wagon = Sim.Rules.Transport.Wagon;
        if (Sim.Rules.HasFacility(Sim.CityId, "wagon"))
            while (budget >= wagon.Price && Sim.PurchaseForRival("wagon", "wagon", wagon.Price) == PurchaseFailure.None)
                budget -= wagon.Price;
        // Stable descending order, including ties between local breeds.
        _horses.Clear();
        foreach (var id in Sim.Stables.BreedsAt(Sim.CityId))
        {
            var b = Sim.Rules.Transport.Breeds[id];
            if (b.Price is not { } price || Sim.CheckPurchase("horse", id, price) != PurchaseFailure.None) continue;
            var ratio = b.Pack / (double)price;
            var i = _horses.Count;
            while (i > 0 && ratio > _horses[i - 1].Ratio) i--;
            _horses.Insert(i, (id, price, ratio));
        }
        // A horse eats 2 food a month (plus any upkeep): worth it only if its carry earns at least twice that.
        foreach (var offer in _horses)
        {
            var breed = Sim.Rules.Transport.Breeds[offer.Id];
            var cost = Sim.Rules.Supply.PerHorseMonth / monthDays * grain * 1.5m + breed.UpkeepMonth / monthDays;
            if (perCapacityDay * breed.Pack < cost * 2) continue;
            while (budget >= offer.Price && Sim.Animals < Sim.FreeAnimals && Sim.PurchaseForRival("horse", offer.Id, offer.Price) == PurchaseFailure.None)
                budget -= offer.Price;
        }
    }

    // ── choosing a trip ────────────────────────────────────────────────────
    internal const double ProvisionPaddingDays = 2;
    internal const double PlanMargin = 0.05;
    internal const double PlanTimePadding = 0.5;
    private readonly record struct Plan(string Good, string Destination, int Units, double Score, bool Held);
    private readonly record struct BuySide(string Good, double Stock, double Usual, Func<double, double>? Curve);
    private readonly BuySide[] _buys;

    private (string City, Journey Route)[] Destinations(string origin)
    {
        var revision = Sim.RouteCostRevision;
        if (revision != _routeRevision)
        {
            _routeRevision = revision;
            _destinations.Clear();
            _supplierKm.Clear();
        }
        var key = (origin, Sim.AllowMountain);
        if (_destinations.TryGetValue(key, out var found)) return found;
        var reachable = new List<(string, Journey)>();
        foreach (var dest in Sim.Rules.Cities.Keys)
            if (dest != origin && Sim.RouteBetween(origin, dest) is { } route && InReach(route))
                reachable.Add((dest, route));
        return _destinations[key] = reachable.ToArray();
    }

    private bool InReach(Journey route) => Data.ReachLegs <= 0 || route.Legs.Count <= Data.ReachLegs;
    private double EstimatedKmPerDay => Sim.Rules.Travel.BaseKmPerDay * Math.Max(0.01, Sim.SpeedForEstimate);
    private double DaysOn(Journey route) => Sim.EffectiveKm(route) / EstimatedKmPerDay;
    private double DaysTo(string city) => Sim.RouteBetween(Sim.CityId, city) is { } route ? DaysOn(route) : 0;
    private double Tariff(string city)
    {
        var c = Sim.Rules.Cities[city];
        return c.Foreign ? (double)Sim.Rules.ForeignTrade.Tariff * Sim.Market.TariffMult(c.Realm) : 0;
    }
    /// <summary>A city that asks for the good and does not make it (a trader would not plan to sell elsewhere).</summary>
    private bool Sells(string city, string good) => Sim.Market.WantsImport(city, good);

    /// <summary>The price it expects in a city it is not standing in: what it saw there, taken as drifting back to the
    /// city's usual price (half way after MemoryFadeDays), or the usual price if it has never seen it.</summary>
    private double Expect(string city, string good, double usual) => Sim.EstimateMarketPrice(city, good, usual, Data.MemoryFadeDays);
    private double ExpectSell(string city, string good) => Expect(city, good, Sim.Market.UsualSellPrice(city, good));
    private double ExpectBuy(string city, string good) => Expect(city, good, Sim.Market.UsualBuyPrice(city, good));

    private bool PlanTrip()
    {
        if (BestPlan(Sim.CityId, live: true) is not { } best) return false;
        ProvisionFor(DaysTo(best.Destination) * (SellsFood(best.Destination) ? 1 : 2));
        var units = best.Good.Length == 0 ? 0 : Math.Min(best.Units, Sim.Capacity - Sim.CargoCount);
        _lastTripFull = units > 0 && units >= Sim.Capacity - Sim.CargoCount - 1;
        while (units > 0 && Sim.Trade(best.Good, true, units).Units == 0) units = units * 3 / 4;
        if (units <= 0 && !best.Held) return false;
        return Sim.BeginTravel(best.Destination);
    }

    /// <summary>Where nobody sells food, a merchant brings food for the way back too.</summary>
    private bool SellsFood(string city) => !Sim.Market.FoodForSale(city).IsEmpty;

    // Without provisions, arriving at another foodless town still leaves a slow trip to a supplier.
    // Only the road network and the towns' products are known, not their current stocks or prices.
    private double DaysToResupply(string city)
    {
        if (_revision != Sim.Market.SupplierRevision)
        {
            _supplierKm.Clear();
            _revision = Sim.Market.SupplierRevision;
        }
        var key = (city, Sim.AllowMountain);
        if (!_supplierKm.TryGetValue(key, out var nearest))
        {
            nearest = double.PositiveInfinity;
            foreach (var supplier in Sim.Rules.Cities.Keys)
                if (SellsFood(supplier) && Sim.RouteBetween(city, supplier) is { } route)
                    nearest = Math.Min(nearest, Sim.EffectiveKm(route));
            _supplierKm[key] = nearest;
        }
        return double.IsFinite(nearest) ? nearest / EstimatedKmPerDay / Sim.Rules.Supply.StarveSpeedMult : 0;
    }

    /// <summary>Take the road's food along where the city sells food (cheaper than inns at 3×).</summary>
    private int ProvisionFor(double days)
    {
        var need = Sim.ProvisionNeed(days);
        if (need <= 0) return 0;
        string? food = null;
        var cheapest = double.PositiveInfinity;
        foreach (var id in Sim.Market.FoodForSale(Sim.CityId))
        {
            var price = Sim.Market.BuyPrice(Sim.CityId, id);
            if (food is null || price < cheapest) { cheapest = price; food = id; }
        }
        if (food is null) return 0;
        need = Math.Min(need, Sim.Capacity - Sim.CargoCount);
        while (need > 0 && Sim.Trade(food, true, need).Units == 0) need /= 2;
        return need;
    }

    /// <summary>The best trip from <paramref name="origin"/>: for each city within reach, what the goods carried should
    /// fetch there plus the best lot to buy at origin for it, per day on the road. Live prices only where the caravan
    /// stands (<paramref name="live"/>); everything else is what the rival expects.</summary>
    private Plan? BestPlan(string origin, bool live)
    {
        var free = Sim.Capacity - Sim.CargoCount;
        var cash = (double)(Sim.Cash - Data.Reserve);
        var cargo = _cargo;
        if (live) Sim.CargoSummary(cargo); else cargo.Clear();
        var carried = TradeGoods(cargo);
        var foreignHere = Tariff(origin);
        var checkSupply = live && Data.PlanResupply && !SellsFood(origin);
        // The caravan and origin stay fixed while comparing destinations. Keep the rules' goods order
        // so that the same lots receive the same random price errors.
        var kmPerDay = EstimatedKmPerDay;
        var count = 0;
        var market = Sim.Market;
        if (free > 0 && cash > 0)
            foreach (var good in market.Available(origin))
                _buys[count++] = live ? new(good, market.BuyStock(origin, good), 0, market.BuyCurve(origin, good))
                    : new(good, market.NormalStock(origin, good), ExpectBuy(origin, good), null);
        Plan? best = null;
        foreach (var (dest, route) in Destinations(origin))
        {
            var days = Sim.EffectiveKm(route) / kmPerDay;
            var foreignThere = Tariff(dest);
            var held = 0.0;
            foreach (var (good, units) in carried)
            {
                if (!Sells(dest, good)) continue;
                var seen = 1 + Data.PriceError * Gaussian();
                var sell = ExpectSell(dest, good) * (Data.Depth ? Sim.Market.SellDepth(dest, good, units) : 1) * (1 - foreignThere) * seen;
                held += Math.Max(0, sell - (double)(cargo[good].Cost / cargo[good].Units)) * units;
            }
            var pick = ""; var pickUnits = 0; var lot = 0.0;
            foreach (ref readonly var side in _buys.AsSpan(0, count))
            {
                if (!Sells(dest, side.Good)) continue;
                var (units, profit) = LotFor(origin, dest, side, free, cash, foreignHere, foreignThere);
                if (units > 0 && profit > lot) { pick = side.Good; pickUnits = units; lot = profit; }
            }
            if (held + lot <= 0) continue;
            if (checkSupply && !SellsFood(dest) && Sim.ProvisionNeed(days) > 0)
                days += DaysToResupply(dest);
            var score = (held + lot) / (days + PlanTimePadding);
            if (best is null || score > best.Value.Score) best = new Plan(pick, dest, pickUnits, score, held > 0);
        }
        return best;
    }

    /// <summary>How many units of the offered good to buy at origin for dest, and the expected profit: add units
    /// while one more still pays 5% over its price. Where the caravan stands the buying side is live (each unit bought
    /// raises the price); elsewhere both sides are expected. With depth the rival also counts on its own lot moving the
    /// prices it expects (draft: easy does not, so it overbuys). Big caravans add units in chunks priced at the chunk's
    /// last unit and halve the chunk at the margin.</summary>
    private (int Units, double Profit) LotFor(string origin, string dest, in BuySide side, int free, double cash,
        double foreignHere, double foreignThere)
    {
        var m = Sim.Market;
        var seen = 1 + Data.PriceError * Gaussian();
        var (good, stock, buyUsual, buyCurve) = side;
        var food = IsFood(good);
        var sellUsual = ExpectSell(dest, good);

        var sellDepth = Data.Depth ? m.SellDepthCurve(dest, good) : null;
        var units = 0; double profit = 0, spent = 0;
        var step = Math.Max(1, free / 32);
        var most = (int)Math.Min(free, Math.Floor(stock));
        while (units < most)
        {
            var n = Math.Min(step, most - units);
            var at = units + n;
            var buy = (buyCurve != null ? buyCurve(stock - at) : buyUsual * (Data.Depth ? m.BuyDepth(origin, good, at) : 1))
                * (1 + foreignHere);
            var sell = sellUsual * (sellDepth?.Invoke(at) ?? 1) * (1 - foreignThere) * seen;
            if (sell - buy <= buy * PlanMargin || spent + buy * n > cash || (food && sell < buy))
            {
                if (step == 1) break;
                step /= 2;
                continue;
            }
            profit += (sell - buy) * n; spent += buy * n; units += n;
        }
        return (units, profit);
    }

    /// <summary>Nothing worth carrying from here: go (with food for the road) to the city within reach where it expects
    /// the best trip.</summary>
    private bool Relocate()
    {
        string? target = null; double bestScore = 0;
        foreach (var (city, route) in Destinations(Sim.CityId))
        {
            if (BestPlan(city, live: false) is not { } plan) continue;
            var score = plan.Score / (1 + DaysOn(route) / 10);
            if (score > bestScore) { bestScore = score; target = city; }
        }
        if (target is null) return false;
        ProvisionFor(DaysTo(target) * (SellsFood(target) ? 1 : 2));
        return Sim.BeginTravel(target);
    }
}
