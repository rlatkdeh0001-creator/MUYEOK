namespace Muyeok.Core;

public sealed record AutoTradeRules(int UnlockPower, int MinStops, int LedgerKeep, PolicyChoice[] Modes,
    PolicyChoice[] Priorities, string DefaultPriority, double? ProvisionPaddingDays = null);
public sealed record AutoOrder(int Buy, int Sell); // -1 = sell all, 0 = skip.
public sealed record AutoStop(string City, Dictionary<string, string> Priority, Dictionary<string, AutoOrder> Orders);
public sealed record RouteMoney(decimal Sales = 0, decimal Purchases = 0, decimal Food = 0)
{
    public decimal Net => Sales - Purchases - Food;
    public RouteMoney Plus(RouteMoney other) => new(Sales + other.Sales, Purchases + other.Purchases, Food + other.Food);
}
public sealed record AutoLap(int Number, int Day, Dictionary<string, RouteMoney> Cities)
{
    public decimal Net => Cities.Values.Sum(c => c.Net);
}
public sealed record AutoTradeSave(bool Unlocked, bool Running, string Mode, List<AutoStop> Stops, int Cursor,
    bool LapOpen, int Laps, RouteMoney Total, List<AutoLap> Book, Dictionary<string, RouteMoney> Current,
    Dictionary<string, RouteMoney> CityTotals);

public sealed partial class Simulation
{
    private readonly List<AutoStop> _autoStops = new();
    private readonly List<AutoLap> _autoBook = new();
    private Dictionary<string, RouteMoney> _autoCurrent = new();
    private readonly Dictionary<string, RouteMoney> _autoCityTotals = new();
    private int _autoCursor;
    private bool _autoLapOpen;
    public bool AutoTradeUnlocked { get; private set; }
    public bool AutoTradeRunning { get; private set; }
    public string AutoMode { get; private set; } = "auto";
    public int AutoCursor => _autoCursor;
    public int AutoLaps { get; private set; }
    public RouteMoney AutoTotal { get; private set; } = new();
    public IReadOnlyDictionary<string, RouteMoney> AutoCityTotals => _autoCityTotals;
    public IReadOnlyList<AutoLap> AutoBook => _autoBook;
    public IReadOnlyList<AutoStop> AutoStops => _autoStops.Select(CloneStop).ToArray();

    private static AutoStop CloneStop(AutoStop stop) => new(stop.City, new(stop.Priority), new(stop.Orders));

    private void CheckAutoTradeUnlock()
    {
        if (!_owner || AutoTradeUnlocked || Rules.AutoTrade is not { } rules || Power < rules.UnlockPower) return;
        AutoTradeUnlocked = true;
        _events.Add(new SimEvent("auto_trade_unlocked", CityId, rules.UnlockPower, 0));
    }

    public bool ConfigureAutoTrade(string mode, IReadOnlyList<AutoStop> stops)
    {
        if (!AutoTradeUnlocked || AutoTradeRunning || Rules.AutoTrade is not { } rules ||
            !rules.Modes.Any(m => m.Id == mode) || stops.Any(s => !Rules.Cities.ContainsKey(s.City) ||
                s.Priority.Any(x => !Rules.Goods.ContainsKey(x.Key) || !rules.Priorities.Any(p => p.Id == x.Value)) ||
                s.Orders.Any(x => !Rules.Goods.ContainsKey(x.Key) || x.Value.Buy < 0 || x.Value.Sell < -1))) return false;
        if (!_autoStops.Select(s => s.City).SequenceEqual(stops.Select(s => s.City)))
        {
            _autoCursor = 0;
            _autoLapOpen = false;
            _autoCurrent.Clear();
        }
        AutoMode = mode;
        _autoStops.Clear();
        _autoStops.AddRange(stops.Select(CloneStop));
        return true;
    }

    public bool StartAutoTrade()
    {
        if (!AutoTradeUnlocked || AutoTradeRunning || Bankrupt || ActiveJourney is not null || Rules.AutoTrade is not { } rules ||
            _autoStops.Count < rules.MinStops || _autoStops.Select(s => s.City).Distinct().Count() < 2 ||
            _autoStops.Where((s, i) => s.City != _autoStops[(i + 1) % _autoStops.Count].City &&
                RouteBetween(s.City, _autoStops[(i + 1) % _autoStops.Count].City) is null).Any() ||
            (_autoStops[_autoCursor].City != CityId && FindRoute(_autoStops[_autoCursor].City) is null)) return false;
        SetManual(false);
        AutoTradeRunning = true;
        DriveAutoRoute();
        return AutoTradeRunning;
    }

    public void StopAutoTrade() => AutoTradeRunning = false;

    private void DriveAutoRoute()
    {
        // Adjacent repeated stops are valid. At least two different cities are required, so this loop always takes a road.
        var repeated = false;
        while (AutoTradeRunning && !Bankrupt && ActiveJourney is null)
        {
            var stop = _autoStops[_autoCursor];
            if (stop.City != CityId)
            {
                if (FindRoute(stop.City) is not { } path) { StopAutoTrade(); return; }
                if (Rules.AutoTrade!.ProvisionPaddingDays is not null)
                    Restock(ProvisionSpans(path.Legs, _autoCursor).First().Units, null);
                StartJourney(path);
                return;
            }
            if (_autoCursor == 0)
            {
                if (_autoLapOpen) FinishAutoLap();
                _autoLapOpen = true;
            }
            var next = _autoStops[(_autoCursor + 1) % _autoStops.Count].City;
            var nextPath = next == CityId ? null : FindRoute(next);
            if (next != CityId && nextPath is null) { StopAutoTrade(); return; }
            var spans = DepartureNeeds(nextPath);
            var target = spans[0].Units;
            var keep = Rules.AutoTrade!.ProvisionPaddingDays is null ? !StocksFood(CityId) :
                repeated || !HasLocalSupply(stop, target);
            SellAtStop(stop, keep ? target : 0);
            // Reserve the largest load, not the sum: eating frees slots before the next purchase.
            var quote = Restock(target, stop, action: ProvisionAction.DepartureBudget);
            if (AutoMode == "manual")
            {
                foreach (var (good, order) in stop.Orders)
                    if (order.Buy > 0) BuyForRoute(good, ManualLoadLimit(good, order.Buy, quote.Units, spans), Cash - quote.Total, false);
            }
            else
            {
                var peak = spans.Skip(1).Select(s => s.Units).DefaultIfEmpty().Max();
                BuyForMode(stop, Math.Max(quote.Units, peak - FoodCarried), quote.Total);
            }
            Restock(target, stop);
            _autoCursor = (_autoCursor + 1) % _autoStops.Count;
            if (nextPath is not null)
            {
                StartJourney(nextPath);
                return;
            }
            repeated = true;
        }
    }

    private void SellAtStop(AutoStop stop, int keepFood)
    {
        var allowLoss = AutoMode == "manual" || Policy.Loss == "allow";
        if (AutoMode == "manual")
        {
            foreach (var (good, order) in stop.Orders)
                if (order.Sell != 0) SellForRoute(good, order.Sell < 0 ? Quantity(good) : order.Sell, allowLoss);
            return;
        }
        foreach (var (good, line) in CargoSummary())
        {
            if (!Market.CanSell(CityId, good)) continue;
            var units = line.Units;
            if (keepFood > 0 && IsFood(good)) units = Math.Min(units, Math.Max(0, FoodCarried - keepFood));

            if (AutoMode == "auto")
            {
                // Count whole units in each pool independently. The trade fills the workshop first.
                var shortage = Math.Floor(Market.WorkshopShortage(CityId, good));
                if (Rules.Population.GroupOf(good) is { } group)
                    shortage += Math.Floor(Market.NeedShortage(CityId, group));
                units = (int)Math.Min(units, shortage);
            }
            SellForRoute(good, units, allowLoss);
        }
    }

    private void SellForRoute(string good, int limit, bool allowLoss)
    {
        if (limit <= 0 || !Market.CanSell(CityId, good)) return;
        var max = Quote(good, false, 0, allowLoss, protectOtherGoods: true).Units;
        var count = Math.Min(limit, max);

        if (count == 0) return;
        var result = Trade(good, false, count, allowLoss, protectOtherGoods: true);
        RecordAutoMoney(CityId, new RouteMoney(Sales: result.Total));
    }

    public double EstimateDays(Journey path) => EffectiveKm(path) / (Rules.Travel.BaseKmPerDay * SpeedForEstimate);
    private double TariffAt(string city) => IsForeign(city) ? (double)Rules.ForeignTrade.Tariff * Market.TariffMult(Rules.Cities[city].Realm) : 0;
    private double ExpectedSell(string city, string good) => EstimateMarketPrice(city, good, Market.UsualSellPrice(city, good), Rules.RivalMemoryFadeDays);

    internal double EstimateMarketPrice(string city, string good, double usual, double halfLife)
    {
        if (!LastSeen.TryGetValue(city, out var seen) || !seen.Prices.TryGetValue(good, out var price)) return usual;
        var fade = Math.Pow(0.5, Math.Max(0, Day - seen.Day) / halfLife);
        return usual + (price - usual) * fade;
    }

    private void BuyForMode(AutoStop stop, int reserveSlots, decimal reserve)
    {
        var rules = Rules.AutoTrade!;
        var auto = AutoMode == "auto";
        var avoidLoss = auto && Policy.Loss != "allow";
        var destinations = _autoStops.Select(s => s.City).Distinct().Where(c => c != CityId)
            .Select(c => (City: c, Path: FindRoute(c)))
            .Where(p => p.Path is not null).Select(p => (p.City, Days: EstimateDays(p.Path!))).ToArray();
        var loopDays = (int)Math.Ceiling(_autoStops.Select((s, i) => RouteBetween(s.City, _autoStops[(i + 1) % _autoStops.Count].City))
            .Where(p => p is not null).Sum(p => EstimateDays(p!)));
        var needs = new Dictionary<string, int>();
        var fulfillment = new Dictionary<string, double>();
        var inputs = new HashSet<string>();
        string? DemandKey(string good) => inputs.Contains(good) ? "workshop:" + good : Rules.Population.GroupOf(good);
        if (auto)
        {
            foreach (var group in Rules.Population.NeedGroups.Keys)
            {
                var asking = destinations.Where(d => Market.DailyNeed(d.City, group) > 0).ToArray();
                needs[group] = asking.Sum(d => (int)Math.Ceiling(Market.DailyNeed(d.City, group) * loopDays));
                fulfillment[group] = asking.Select(d => Market.NeedFulfillment(d.City, group)).DefaultIfEmpty(1).Min();
            }
            foreach (var good in Rules.Goods.Keys)
            {
                var asking = destinations.Where(d => Market.IsWorkshopInput(d.City, good)).ToArray();
                if (asking.Length == 0) continue;
                inputs.Add(good);
                needs[DemandKey(good)!] = asking.Sum(d => (int)Math.Ceiling(Market.WorkshopDemand(d.City, good) * loopDays));
                fulfillment[DemandKey(good)!] = asking.Min(d => Market.WorkshopFulfillment(d.City, good));
            }
            foreach (var (good, line) in CargoSummary())
                if (DemandKey(good) is { } group) needs[group] = Math.Max(0, needs[group] - (line.Units - ExpiredCount(good)));
        }
        foreach (var priority in rules.Priorities.Select(p => p.Id).Where(p => p != "forbid"))
        {
            var candidates = Rules.Goods.Keys.Where(g => Market.CanBuy(CityId, g) &&
                stop.Priority.GetValueOrDefault(g, rules.DefaultPriority) == priority).ToList();
            while (candidates.Count > 0 && Capacity > CargoCount + reserveSlots && Cash > reserve)
            {
                (string Good, int Units, double Fulfillment, double Score)? best = null;
                foreach (var good in candidates)
                {
                    var group = DemandKey(good);
                    var limit = Capacity - CargoCount - reserveSlots;
                    if (auto) limit = group is null ? 0 : Math.Min(limit, needs.GetValueOrDefault(group));
                    var quote = Affordable(good, limit, Cash - reserve);
                    if (!quote.Allowed) continue;
                    var fill = auto ? fulfillment[group!] : 0;
                    foreach (var dest in destinations)
                    {
                        var pays = auto ? (inputs.Contains(good) ? Market.IsWorkshopInput(dest.City, good) : Market.Accepts(dest.City, good))
                            : Market.CanSell(dest.City, good);
                        if (!pays) continue;
                        var raw = ExpectedSell(dest.City, good);
                        var price = raw * (1 - TariffAt(dest.City));
                        var units = quote.Units;
                        if (!auto)
                        {
                            var stock = Market.BuyStock(CityId, good);
                            units = MaxMatching(units, n => price * Market.SellDepth(dest.City, good, n) >
                                Market.BuyPriceAt(CityId, good, stock - n) * (1 + TariffAt(CityId)) * (1 + RivalCompany.PlanMargin));
                            if (units == 0) continue;
                        }
                        var local = units == quote.Units ? quote : Quote(good, true, units);
                        var depth = Market.SellDepth(dest.City, good, units);
                        // Like the sale rule, the draft purchase veto judges the batch before customs.
                        if (avoidLoss && raw * depth * units < (double)local.Total / (1 + TariffAt(CityId))) continue;
                        var profit = price * depth * units - (double)local.Total;
                        var score = auto ? profit : profit / (dest.Days + RivalCompany.PlanTimePadding);
                        if (best is null || fill < best.Value.Fulfillment || fill == best.Value.Fulfillment && score > best.Value.Score)
                            best = (good, units, fill, score);
                    }
                }
                if (best is not { } pick) break;
                var bought = BuyForRoute(pick.Good, pick.Units, Cash - reserve, false);
                candidates.Remove(pick.Good);
                if (auto && DemandKey(pick.Good) is { } groupId) needs[groupId] -= bought.Units;
            }
        }
    }

    private int FoodTarget(double days) =>
        (int)Math.Ceiling(FoodPerMonth * (days + RivalCompany.ProvisionPaddingDays) / Rules.Time.GameDaysPerMonth);

    internal int ProvisionNeed(double days) => FoodTarget(days) - FoodCarried;

    private TradeQuote Affordable(string good, int limit, decimal budget, string? waypoint = null)
    {
        var city = waypoint ?? CityId;
        if (limit <= 0 || budget <= 0 || !Market.CanBuy(city, good)) return default;
        var max = (int)Math.Min(Math.Min(limit, Capacity - CargoCount), Math.Floor(Market.BuyStock(city, good)));
        TradeQuote Price(int n) => Plan(good, true, n, false, false, false, out _, waypoint);
        var count = MaxMatching(max, n => Price(n) is { Allowed: true } q && q.Total <= budget);
        return count == 0 ? default : Price(count);
    }

    private static int MaxMatching(int high, Func<int, bool> allowed)
    {
        var low = 0;
        while (low < high)
        {
            var mid = low + (high - low - 1) / 2 + 1;
            if (allowed(mid)) low = mid; else high = mid - 1;
        }
        return low;
    }

    private TradeQuote BuyForRoute(string good, int limit, decimal budget, bool food, string? waypoint = null, bool quoteOnly = false)
    {
        var quote = Affordable(good, limit, budget, waypoint);
        if (quoteOnly || !quote.Allowed) return quote;
        var result = ExecuteTrade(good, true, quote.Units, false, false, waypoint);
        RecordAutoMoney(waypoint ?? CityId, food ? new RouteMoney(Food: result.Total) : new RouteMoney(Purchases: result.Total));
        return result;
    }

    private void RecordAutoMoney(string city, RouteMoney money)
    {
        if (AutoTradeRunning && _autoLapOpen)
            _autoCurrent[city] = (_autoCurrent.GetValueOrDefault(city) ?? new()).Plus(money);
    }

    private void FinishAutoLap()
    {
        _autoBook.Add(new AutoLap(++AutoLaps, Day, _autoCurrent));
        foreach (var (city, money) in _autoCurrent)
        {
            AutoTotal = AutoTotal.Plus(money);
            _autoCityTotals[city] = (_autoCityTotals.GetValueOrDefault(city) ?? new()).Plus(money);
        }
        _autoCurrent = new();
        if (_autoBook.Count > Rules.AutoTrade!.LedgerKeep) _autoBook.RemoveAt(0);
    }

    private AutoTradeSave? SaveAutoTrade() => Rules.AutoTrade is null || (!AutoTradeUnlocked && _autoStops.Count == 0) ? null :
        new(AutoTradeUnlocked, AutoTradeRunning, AutoMode, _autoStops.Select(CloneStop).ToList(), _autoCursor, _autoLapOpen,
            AutoLaps, AutoTotal, _autoBook.ToList(), new(_autoCurrent), new(_autoCityTotals));

    private void LoadAutoTrade(AutoTradeSave? state)
    {
        if (Rules.AutoTrade is null) return;
        _events.RemoveAll(e => e.Kind == "auto_trade_unlocked");
        if (state is null)
        {
            AutoTradeUnlocked = false;
            CheckAutoTradeUnlock();
            return;
        }
        AutoTradeUnlocked = state.Unlocked;
        AutoMode = state.Mode;
        _autoStops.AddRange(state.Stops.Select(CloneStop));
        _autoCursor = state.Cursor;
        _autoLapOpen = state.LapOpen;
        AutoLaps = state.Laps;
        AutoTotal = state.Total;
        _autoBook.AddRange(state.Book);
        _autoCurrent = new(state.Current);
        foreach (var (city, total) in state.CityTotals) _autoCityTotals.Add(city, total);
        AutoTradeRunning = state.Running && !Bankrupt;
    }
}
