namespace Muyeok.Core;

public enum TradeFailure { None, InTransit, NoListing, NotSold, NoStock, NoSpace, NoCash, NoCargo, Expired, Loss, Bankrupt }
public enum PurchaseFailure { None, InTransit, NoFacility, NegativeCash, NoCash, NoHorses, SoldOut, HerdLimit, Bankrupt }

public readonly record struct TradeQuote(int Units, decimal Total, TradeFailure Failure)
{
    public bool Allowed => Units > 0;
    public decimal Average => Units == 0 ? 0 : Total / Units;
    /// <summary>What the lots cost when they were bought (a sale; customs paid then included). A purchase: the total.</summary>
    public decimal Cost { get; init; }
}

public sealed record Encounter(string Tier, string Name, double EnemyPower, double WinChance, string NearCity);
public sealed record OfflineReport(double Days, decimal CashBefore, decimal CashAfter, string CityBefore, string Place,
    IReadOnlyDictionary<string, int> EventCounts, bool Bankrupt)
{
    internal IReadOnlyList<RoadUpgrade> RoadChanges { get; init; } = Array.Empty<RoadUpgrade>();
}

public enum RumorFailure { None, InTransit, NoCash, Bankrupt }
/// <summary>Kind: event (Place = realm, Subject = event id, Stage 0/1/2), coming (an announced event),
/// road (Place = opposite city, Subject = next tier), shortage or glut (Place = city, Subject = goods class).</summary>
public sealed record Rumor(string Kind, string Place, string Subject, double Deviation, int Stage);
public sealed record RumorResult(RumorFailure Failure, IReadOnlyList<Rumor> Rumors);
public sealed record MarketMemory(int Day, IReadOnlyDictionary<string, double> Prices);
/// <summary>One good in the cargo: units, their total cost and the earliest day one was bought.</summary>
public readonly record struct CargoLine(int Units, decimal Cost, int FirstDay);
public sealed record SimEvent(string Kind, string City, int Units, decimal Amount)
{
    public string Detail { get; init; } = "";
    /// <summary>A second subject: the potion spent (potion_used) or the 상행 원칙 value acted on (meet_policy, meet_passed).</summary>
    public string Item { get; init; } = "";
}
public sealed record Offer(string Kind, string Id, string Label, decimal Price, PurchaseFailure Failure)
{
    public bool Allowed => Failure == PurchaseFailure.None;
}

public sealed partial class Simulation
{
    private readonly List<Lot> _cargo = new();
    private readonly List<(int Left, int Day, int Index, int Count)> _mealBatches = new();
    private double _timeDays;
    private readonly RoutePlanner _routes;
    private double _journeyPos;     // km travelled along the active plan
    private int _legIndex;
    private double _legEndOffset;   // km from plan start to the end of the current leg
    private readonly Dictionary<string, MarketMemory> _memory = new();
    private readonly HashSet<string> _foodClasses;
    private readonly List<string> _horses = new();
    private readonly string[] _tradeClasses;
    private readonly double[] _levelThresholds;
    private int _horseCapacity;
    private decimal _horseUpkeep;
    private int _foodPortion;       // consumption counted in 1/30 of a food unit
    private int _positiveStreak;
    private readonly List<SimEvent> _events = new();
    private ulong _rng;
    private int _stallDays;

    public Simulation(Balance rules, string startCity, ulong seed = 0x9E3779B97F4A7C15UL)
        : this(rules, startCity, seed, null, null, rules.Player.StartingCash)
    {
        // Rival companies share this market and these stables (P2, RIVALS.md: same rules, same market).
        var i = 0UL;
        foreach (var rival in rules.Rivals)
        {
            i++;
            var rivalSim = new Simulation(rules, rival.StartCity, seed ^ (0xA24BAED4963EE407UL * i), Market, Stables, rival.StartingCash);
            _rivals.Add(new RivalCompany(rival, rivalSim, seed ^ (0x9FB21C651E98DF25UL * i)));
        }
    }

    private Simulation(Balance rules, string startCity, ulong seed, Market? market, Stables? stables, decimal cash)
    {
        if (!rules.Cities.ContainsKey(startCity)) throw new ArgumentException("Unknown starting city", nameof(startCity));
        Rules = rules;

        _foodClasses = new(rules.FoodRule.Classes, StringComparer.Ordinal);
        _tradeClasses = rules.Goods.Values.Select(g => g.Class).Distinct().ToArray();
        var tl = rules.TradeLevel;
        _levelThresholds = new double[tl.MaxLevel];
        for (var i = 0; i < _levelThresholds.Length; i++)
            _levelThresholds[i] = tl.XpBase * (Math.Pow(tl.Growth, i + 1) - 1);
        _owner = market is null;
        Market = market ?? new Market(rules, seed ^ 0xD1B54A32D192ED03UL);
        _routes = new RoutePlanner(this);
        if (rules.Travel.Tiered) Market.Roads.Changed += OnRoadsChanged;
        CityId = startCity;
        Cash = cash;
        var party = rules.Player.StartParty ?? new StartParty(new[] { "normal" }, 0);
        _horses.AddRange(party.Horses);
        RecountHorses();
        Wagons = party.Wagons;
        Stables = stables ?? new Stables(rules.Transport);
        _rng = seed == 0 ? 1 : seed;
        if (!_owner) AutoResolve = true;
        Policy = rules.PolicyRules?.Start ?? BeforePolicy;
        RememberCity();
        CheckAutoTradeUnlock();
    }

    private readonly bool _owner;
    private readonly List<RivalCompany> _rivals = new();
    /// <summary>AI companies on the same market (P2).</summary>
    public IReadOnlyList<RivalCompany> Rivals => _rivals;
    /// <summary>Every rival is bankrupt: the player has won (RIVALS.md 2).</summary>
    public bool Victory { get; private set; }

    /// <summary>Route between any two cities for this caravan (mountain roads only without wagons that cannot climb).</summary>
    public Journey? RouteBetween(string a, string b) => _routes.Find(a, b, AllowMountain);

    /// <summary>Days since the oldest lot of this good was bought.</summary>
    public int OldestLotAge(string good) => _cargo.Where(l => l.Good == good).Select(l => Day - l.Day).DefaultIfEmpty(0).Max();

    public Balance Rules { get; }
    public Market Market { get; }
    public string CityId { get; private set; }
    public TravelPlan? ActiveJourney { get; private set; }
    public string? Destination => ActiveJourney?.Destination;
    public int LegIndex => _legIndex;
    /// <summary>Km travelled on the current leg.</summary>
    public double LegKmElapsed => ActiveJourney is { } journey
        ? Math.Clamp(journey.Legs[_legIndex].Km - (_legEndOffset - _journeyPos), 0, journey.Legs[_legIndex].Km) : 0;
    /// <summary>Remaining physical distance, independent of speed.</summary>
    public double RemainingKm => ActiveJourney is { } active ? Math.Max(0, active.TotalKm - _journeyPos) : 0;
    public int TravelDaysLeft { get; private set; }
    public int Day { get; private set; }
    public decimal Cash { get; private set; }

    /// <summary>Debug and UI tests only.</summary>
    public void DebugSetCash(decimal cash)
    {
        var change = cash - Cash;
        Cash = cash;
        CashBook?.Invoke("debug", CityId, "", 0, change);
    }

    /// <summary>Called after every change of cash (kind, city, subject, units, amount): a company's books listen here
    /// (user decision 2026-12-10: a rival's trades must leave a record).</summary>
    internal Action<string, string, string, int, decimal>? CashBook { get; set; }
    public int CargoCount
    {
        get
        {
            var total = 0;
            foreach (var lot in _cargo) total += lot.Units;
            return total;
        }
    }
    // The experimental merge metric counts logical lots in the save, not storage arrays.
    internal int CargoBatches => Rules.CargoMerge.Enabled ? _cargo.Count : CargoCount;
    public IReadOnlyDictionary<string, MarketMemory> LastSeen => _memory;

    // ── party, supply, finance ─────────────────────────────────────────────
    public Stables Stables { get; }
    public int Wagons { get; private set; }
    private Wagon WagonRule => Rules.Transport.Wagon;
    public IReadOnlyList<string> Horses => _horses;
    public int People => 1;
    public bool Hungry { get; private set; }
    public int HungerDebt { get; private set; }
    public int NegativeDays { get; private set; }
    public bool Bankrupt { get; private set; }
    public Dictionary<string, double> SkillXp { get; } = new();
    public Dictionary<string, double> Invest { get; } = new();
    public Dictionary<string, double> FoodGauge { get; } = new();

    // ── P1b: manual travel, encounters, desert ────────────────────────────
    /// <summary>Manual driving: the same world time covers twice the distance (user decision 2026-12-04).</summary>
    public bool Manual { get; private set; }
    /// <summary>Offline / auto mode resolves encounters by rule instead of waiting for the player.</summary>
    public bool AutoResolve { get; set; }
    public Encounter? PendingEncounter { get; private set; }
    public int StallDays => _stallDays;
    public int Camels { get; private set; }
    /// <summary>Desert speed bonus from camels: +1% per head up to 50 (user decision 2026-12-04).</summary>
    public double DesertBonus { get; private set; }

    private void RecountHorses()
    {
        var breeds = Rules.Transport.Breeds;
        _horseCapacity = Camels = 0;
        _horseUpkeep = 0m;
        foreach (var id in _horses)
        {
            var breed = breeds[id];
            _horseCapacity = checked(_horseCapacity + breed.Pack);
            _horseUpkeep += breed.UpkeepMonth;
            if (breed.DesertSpeedPerHead.HasValue) Camels++;
        }
        var camel = breeds.Values.FirstOrDefault(b => b.DesertSpeedPerHead.HasValue);
        DesertBonus = camel is null ? 0 : Math.Min(Camels, camel.DesertSpeedCapHeads ?? int.MaxValue) * camel.DesertSpeedPerHead!.Value;
    }
    public int Animals => _horses.Count;
    /// <summary>Speed multiplier for route estimates in town (no road-specific effects).</summary>
    public double SpeedForEstimate => (Wagons > 0 ? WagonRule.Speed : 1.0) * SizeMult * (Manual ? Rules.ManualTravel.SpeedMult : 1.0);
    // ── trade levels (user decision 2026-12-04, Fable plan A) ──────────────
    /// <summary>Sub level per goods class: Lv n needs xp_base × (growth^n − 1) cumulative merit, capped.</summary>
    public int TradeLevel(string goodsClass)
    {
        var xp = SkillXp.GetValueOrDefault(goodsClass);
        var level = 0;
        while (level < _levelThresholds.Length && xp >= _levelThresholds[level]) level++;
        return level;
    }

    public int TotalTradeLevel
    {
        get
        {
            // SkillXp is writable by callers. Cache only rules, never the level itself.
            var sum = 0;
            foreach (var cls in _tradeClasses) sum = checked(sum + TradeLevel(cls));
            return sum;
        }
    }
    /// <summary>Animals that travel without a size penalty: 100 + total trade level.</summary>
    public int FreeAnimals => Rules.Travel.SizePenalty.FreeAnimals + TotalTradeLevel * Rules.TradeLevel.FreeAnimalsPerTotalLevel;
    /// <summary>Speed reaches 1% at free + 99; no more animals can be bought beyond that (user decision 2026-12-04).</summary>
    public int MaxAnimals
    {
        get
        {
            var s = Rules.Travel.SizePenalty;
            return FreeAnimals + (int)Math.Round((1 - s.MinMult) / s.PenaltyPerExtra);
        }
    }
    /// <summary>Big caravans are slower: −1% per animal beyond the free limit, down to 1%.</summary>
    public double SizeMult
    {
        get
        {
            var s = Rules.Travel.SizePenalty;
            return Math.Max(s.MinMult, 1 - s.PenaltyPerExtra * Math.Max(0, Animals - FreeAnimals));
        }
    }
    public double Power
    {
        get
        {
            var p = Rules.Encounters.Power;
            return People * p.PerPerson + _horses.Count * p.PerHorse + Wagons * p.PerWagon;
        }
    }
    public double WinChance(string tier) => Power / (Power + Rules.Encounters.Tiers[tier].Power);
    public bool OnDesertRoad => ActiveJourney is { } j && _routes.Terrain(j.Legs[_legIndex].Road).Desert;
    public bool IsForeign(string city) => Rules.Cities[city].Foreign;

    public bool SetManual(bool on)
    {
        if (on && (ActiveJourney is null || AutoResolve || Bankrupt || AutoTradeRunning)) return false;
        Manual = on;
        UpdateTravelDaysLeft();
        return true;
    }

    public int Capacity => Rules.Player.CargoCapacity
        ?? Wagons * WagonRule.Cargo + _horseCapacity;
    public int FoodPerMonth => People * Rules.Supply.PerPersonMonth + _horses.Count * Rules.Supply.PerHorseMonth;
    public decimal UpkeepPerMonth => _horseUpkeep + Wagons * WagonRule.UpkeepMonth;
    public int FoodCarried
    {
        get
        {
            var units = 0;
            foreach (var lot in _cargo)
                if (IsFood(lot.Good) && Remaining(lot) != 0) units += lot.Units;
            return units;
        }
    }
    public decimal MonthlyInterestRate => Math.Min(Rules.Finance.InterestMonthlyBase
        + Rules.Finance.InterestStep * (NegativeDays / Rules.Time.GameDaysPerMonth), Rules.Finance.InterestMax);
    internal bool AllowMountain => Wagons == 0 || WagonRule.Mountain > 0;
    private bool EventIn(string realm) => Market.ActiveEvents.Keys.Any(k => k.Realm == realm);

    private bool IsFood(string good) => _foodClasses.Contains(Rules.Goods[good].Class);

    public IReadOnlyList<SimEvent> DrainEvents()
    {
        if (_events.Count == 0) return Array.Empty<SimEvent>();
        var copy = _events.ToList();
        _events.Clear();
        return copy;
    }

    // ── routes ─────────────────────────────────────────────────────────────
    public IReadOnlyList<Route> WorldRoutes => Market.Roads.Routes;
    public int RoadRevision => Market.Roads.Revision;
#if DEBUG
    public bool DebugRoadTier(string a, string b, int step) => _owner && Market.Roads.Step(a, b, step);
#endif

    private void OnRoadsChanged()
    {
        _routes.ReloadRoads();
        if (ActiveJourney is not { } current) return;
        // Preserve positions, direction, route choice and mid-leg turn offsets. Only the pace changes.
        var legs = current.Legs.Select(leg => leg with { Road = _routes.Direct(leg.A).Single(r => r.B == leg.B) });
        ActiveJourney = new TravelPlan(Array.AsReadOnly(legs.ToArray()));
        UpdateTravelDaysLeft();
    }

    public IEnumerable<Route> DirectRoutes() => _routes.Direct(CityId, AllowMountain);
    public IEnumerable<(string City, double Km)> Connections() => DirectRoutes().Select(leg => (leg.B, leg.Km));

    public Journey? FindRoute(string destination) => _routes.Find(CityId, destination, AllowMountain);

    public bool BeginTravel(string city) => !AutoTradeRunning && StartJourney(FindRoute(city));

    public bool BeginDirectTravel(string city)
    {
        var leg = DirectRoutes().FirstOrDefault(r => r.B == city);
        return !AutoTradeRunning && leg is not null && StartJourney(new Journey(Array.AsReadOnly(new[] { leg })));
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
        // Physical offset from A, including any earlier reroute.
        var fromA = leg.StartOffset + LegKmElapsed;
        // A second reversal restores eligibility only when the last waypoint was known.
        var goingForward = Via(leg with { StartOffset = fromA }, city);
        var goingBack = Via(leg with
        {
            Road = leg.Road.Reverse(), StartOffset = leg.Road.Km - fromA,
            Returning = Market.Roads.Progress != null && !leg.DirectionUnknown && !leg.Returning
        }, city);
        if (goingForward is null) return goingBack;
        if (goingBack is null) return goingForward;
        var forward = Rules.Travel.Offroad is null ? goingForward.TotalKm <= goingBack.TotalKm
            : EstimateDays(goingForward) <= EstimateDays(goingBack);
        return forward ? goingForward : goingBack;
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
        if (AutoTradeRunning || Bankrupt || city == Destination || PreviewReroute(city) is not { } plan) return false;
        SetPlan(plan);
        AdvanceTime(0); // If the traveler is already at the new endpoint, arrive now.
        return true;
    }

    private void SetPlan(TravelPlan journey)
    {
        ActiveJourney = journey;
        _journeyPos = 0;
        _legIndex = 0;
        _legEndOffset = journey.Legs[0].Km;
        UpdateTravelDaysLeft();
    }

    /// <summary>Speed multiplier on the current leg (× base km per day).</summary>
    public double TravelRate => _stallDays > 0 ? 0 : MovingRate;

    private double MovingRate => ActiveJourney is { } j
        ? RoadRate(j.Legs[_legIndex].Road, SpeedForEstimate, Hungry)
        : SpeedForEstimate * (Hungry ? Rules.Supply.StarveSpeedMult : 1);

    internal double RoadRate(Route road, double rate = 1, bool hungry = false)
    {
        var terrain = _routes.Terrain(road);
        if (terrain.Desert) rate *= 1 + DesertBonus;
        if (Wagons > 0 && terrain.Mountain) rate *= WagonRule.Mountain;
        if (Rules.Travel.Links is not null)
            rate *= Rules.Travel.Speed(road.Tier);
        if (hungry) rate *= Rules.Supply.StarveSpeedMult;
        return rate * Market.SpeedMult(road.A, road.B);
    }

    private double DaysOn(Route road, double km, bool hungry = false)
    {
        var speed = RoadRate(road, SpeedForEstimate, hungry) * Rules.Travel.BaseKmPerDay;
        return speed > 0 ? km / speed : double.PositiveInfinity;
    }

    /// <summary>Fractional days at the caravan's current pace and the current weather, without future delays.</summary>
    public double EstimateDays(Route road) => DaysOn(road, road.Km);
    internal int RouteCostRevision => _routes.RefreshCosts();
    internal double EffectiveKm(Journey path)
    {
        if (Rules.Travel.Links is null) return path.TotalKm;
        var km = 0.0;
        foreach (var road in path.Legs) km += road.Km / RoadRate(road);
        return km;
    }
    public double EstimateDays(TravelLeg leg) => DaysOn(leg.Road, leg.Km);
    public double EstimateDays(TravelPlan plan) => PlanDays(plan, 0, plan.Legs[0].Km);

    // Hunger ends at the next town; delays count down on day ticks, not on road distance.
    private double PlanDays(TravelPlan plan, int index, double firstKm)
    {
        var days = Math.Max(0, _stallDays - (_timeDays - Day)) + DaysOn(plan.Legs[index].Road, firstKm, Hungry);
        for (var i = index + 1; i < plan.Legs.Count; i++) days += EstimateDays(plan.Legs[i]);
        return days;
    }

    public double RemainingTravelDays => ActiveJourney is { } plan
        ? PlanDays(plan, _legIndex, Math.Max(0, _legEndOffset - _journeyPos)) : 0;

    private void UpdateTravelDaysLeft()
    {
        if (ActiveJourney is null) { TravelDaysLeft = 0; return; }
        if (Rules.Travel.Offroad is not null)
        {
            TravelDaysLeft = (int)Math.Ceiling(RemainingTravelDays - 1e-9);
            return;
        }
        var rate = MovingRate;
        TravelDaysLeft = rate <= 0 ? 0 : (int)Math.Ceiling(RemainingKm / (rate * Rules.Travel.BaseKmPerDay) - 1e-9) + _stallDays;
    }

    // ── time ───────────────────────────────────────────────────────────────
    public void AdvanceDay() => AdvanceTime(1);

    public bool AdvanceTime(double days) => AdvanceTo(_timeDays + days);

    private double WaypointTime(double rate) => ActiveJourney is null || rate <= 0
        ? double.PositiveInfinity
        : _timeDays + Math.Max(0, _legEndOffset - _journeyPos) / (rate * Rules.Travel.BaseKmPerDay);

    private bool SharesTravelClock(Simulation sim) => sim.ActiveJourney is not null &&
        !sim.Bankrupt && sim.PendingEncounter is null && sim._timeDays == _timeDays;

    // A day tick can change the weather even when no road can open. Stop at the first
    // waypoint or new day and recompute speeds after the events there, never across legs.
    private double SharedBoundary(double waypoint, int nextDay)
    {
        if (!_owner || _rivals.Count == 0 || Market.Roads.Progress is null)
            return double.PositiveInfinity;

        var first = Math.Min(waypoint, nextDay);
        foreach (var rival in _rivals)
        {
            var sim = rival.Sim;
            if (SharesTravelClock(sim)) first = Math.Min(first, sim.WaypointTime(sim.TravelRate));
        }
        return first;
    }

    private void MoveRivalsToBoundary(double time)
    {
        foreach (var rival in _rivals)
        {
            var sim = rival.Sim;
            if (!SharesTravelClock(sim)) continue;
            var rate = sim.TravelRate;
            // Snap the due endpoint: rounding the distance back into a time must not defer
            // this arrival or schedule the same zero-duration boundary forever.
            if (sim.WaypointTime(rate) == time) sim._journeyPos = sim._legEndOffset;
            else sim.Move(time - sim._timeDays, rate);
            sim._timeDays = time;
        }
    }

    /// <summary>Runs the clock up to the given world time (rivals are kept at the same moment as the player).</summary>
    internal bool AdvanceTo(double target)
    {
        if (Bankrupt) return false;
        target = Math.Max(target, _timeDays);
        var previousDay = Day;
        var previousTravelDays = TravelDaysLeft;
        var passedCity = false;
        var meetBefore = PendingMeet;
        // Interleave market ticks, waypoints and road watches (rival meetings); an exact tie runs the day tick first.
        while (!Bankrupt)
        {
            if (PendingEncounter is not null) break; // the world waits for the player's choice
            var nextDay = Day + 1;
            var rate = TravelRate;
            var waypoint = WaypointTime(rate);
            var watch = WatchingRoads ? _timeDays + Rules.RivalMeet!.CheckDays : double.PositiveInfinity;
            var next = Math.Min(Math.Min(nextDay, waypoint), watch);
            var boundary = SharedBoundary(waypoint, nextDay);
            if (boundary <= next && boundary <= target)
            {
                // Move only. DayTick/AfterStep still own the events at this instant, in the
                // usual order, so neither new weather nor a new tier can apply retroactively.
                MoveRivalsToBoundary(boundary);
                if (boundary < target) next = boundary;
            }
            if (next > target)
            {
                Move(target - _timeDays, rate);
                _timeDays = target;
                AfterStep();
                break;
            }
            Move(next - _timeDays, rate);
            _timeDays = next;
            if (next == nextDay)
                DayTick(nextDay);
            else if (next == waypoint && ActiveJourney is { } journey)
            {
                _journeyPos = _legEndOffset;
                var leg = journey.Legs[_legIndex];
                var city = leg.B;
                if (leg.CountsPassage) Market.Roads.Progress?.Cross(leg.A, city, Day);
                Remember(city);
                passedCity = true;
                if (HungerDebt > 0) ForcedFood(city);
                _legIndex++;
                if (_legIndex == journey.Legs.Count)
                {
                    CityId = city;
                    ActiveJourney = null;
                    Manual = false;
                    _stallDays = 0;
                    if (AutoTradeRunning) DriveAutoRoute();
                }
                else
                {
                    _legEndOffset += journey.Legs[_legIndex].Km;
                    if (AutoTradeRunning && Rules.AutoTrade?.ProvisionPaddingDays is not null)
                        RefillAtWaypoint(city, journey);
                }
            }
            AfterStep();
        }
        UpdateTravelDaysLeft();
        return passedCity || previousDay != Day || previousTravelDays != TravelDaysLeft || !ReferenceEquals(meetBefore, PendingMeet);
    }

    private void Move(double dt, double rate)
    {
        if (ActiveJourney is not null && dt > 0) _journeyPos = Math.Min(_legEndOffset, _journeyPos + dt * rate * Rules.Travel.BaseKmPerDay);
    }

    private void DayTick(int nextDay)
    {
        // National events are not written to the company log (user decision 2026-12-04): learn them at the inn or by visiting.
        if (_owner)
        {
            Market.AdvanceDay(_catchingUp);
            Stables.AdvanceDay();
        }
        Day = nextDay;
        if (_stallDays > 0) _stallDays--;
        var upkeep = UpkeepPerMonth / Rules.Time.GameDaysPerMonth;
        if (upkeep != 0)
        {
            Cash -= upkeep;
            CashBook?.Invoke("upkeep", CityId, "", 0, -upkeep);
        }
        ConsumeFood();
        ApplyFinance();
        if (ActiveJourney is null) RememberCity();
        else if (!Bankrupt && _stallDays == 0) RollEncounter();
        if (_owner)
        {
            TickRivals();
            Market.Roads.Progress?.CheckDay(Day);
        }
    }

    /// <summary>Rivals live the same day on the shared market, then decide (P2).</summary>
    private void TickRivals()
    {
        foreach (var rival in _rivals)
        {
            if (rival.Bankrupt) continue;
            rival.Sim.AdvanceTo(_timeDays); // the rest of its day: it moved along with the player during the day
            rival.Act();
            if (rival.Bankrupt) _events.Add(new SimEvent("rival_bankrupt", rival.Sim.CityId, 0, rival.Sim.Cash) { Detail = rival.Name });
        }
        if (!Victory && _rivals.Count > 0 && !HasActiveRival())
        {
            Victory = true;
            _events.Add(new SimEvent("victory", CityId, 0, Cash));
        }
    }

    // ── inn rumours (user decision 2026-12-04) ────────────────────────────
    private int _rumorDay = -1;
    private string _rumorCity = "";
    private int _rumorIndex;
    private HashSet<RumorKey>? _heardRumors;
    private bool UsesRumorTopics => Rules.Travel.Progression?.RumorFraction is not null || Rules.WarCycle is { Auto: true };

    private static RumorKey Topic(Rumor item) => new(item.Kind, item.Place, item.Subject);

    // A pre-R3 cursor counts events and prices at the last inn, even after leaving town.
    private IEnumerable<RumorKey>? LegacyRumorTopics()
    {
        if (_rumorIndex <= 0 || _rumorDay != Day || !Rules.Cities.ContainsKey(_rumorCity)) return null;
        return RumorPoolFor(_rumorCity).Where(item => item.Kind is not ("road" or "rally" or "tension"))
            .Take(_rumorIndex).Select(Topic);
    }

    /// <summary>
    /// Everything the inn here could tell today, in the order it is told:
    /// - events in this country; a border city also hears the countries its roads cross into; the capital may hear
    ///   the rest of the world (at random each day);
    /// - local road work, then prices more than ±30% off the usual in cities one road away.
    /// </summary>
    public IReadOnlyList<Rumor> RumorPool() => RumorPoolFor(CityId);

    private IReadOnlyList<Rumor> RumorPoolFor(string innCity)
    {
        var r = Rules.Rumors;
        var here = Rules.Cities[innCity];
        var realms = new List<string> { here.Realm };
        foreach (var route in Market.CityRoads(innCity))
        {
            var other = Rules.Cities[route.A == innCity ? route.B : route.A].Realm;
            if (!realms.Contains(other)) realms.Add(other);
        }
        var list = new List<Rumor>();
        // The pre-tension hint is local; the capital's world draw applies only to national events.
        foreach (var realm in realms)
            if (Market.RallyRumor(realm)) list.Add(new Rumor("rally", realm, "", 0, 0));
        if (here.Capital)
            foreach (var realm in Market.RealmIds.Where(x => !realms.Contains(x)))
                if (DayHash(realm) < r.CapitalWorldChance) realms.Add(realm);
        // One story per actual pair, even at an inn that sees both national events.
        if (Rules.WarCycle is { Auto: true } && Market.ExportWars() is { } wars)
            foreach (var war in wars)
                if (war.Phase == WarPhase.Tension && (realms.Contains(war.A) || realms.Contains(war.B)))
                    list.Add(new Rumor("tension", war.A, war.B, 0, new ActiveEvent(war.DaysLeft, Rules.WarCycle.TensionDays).Stage));
        foreach (var realm in realms)
        {
            foreach (var ((rr, id), a) in Market.ActiveEvents.Where(e => e.Key.Realm == realm).OrderBy(e => e.Key.Event, StringComparer.Ordinal))
                if (id != "tension") list.Add(new Rumor("event", rr, id, 0, a.Stage));
            foreach (var ((rr, id), _) in Market.PendingEvents.Where(e => e.Key.Realm == realm).OrderBy(e => e.Key.Event, StringComparer.Ordinal))
                list.Add(new Rumor("coming", rr, id, 0, 0));
        }
        if (Market.Roads.Progress is { } progress) list.AddRange(progress.Hints(innCity));
        var prices = new List<Rumor>();
        foreach (var route in Market.CityRoads(innCity))
        {
            var city = route.A == innCity ? route.B : route.A;
            foreach (var cls in Rules.Goods.Where(g => Market.HasListing(city, g.Key)).GroupBy(g => g.Value.Class))
            {
                var dev = cls.Select(g => Market.Deviation(city, g.Key) - 1).OrderByDescending(Math.Abs).First();
                if (Math.Abs(dev) > r.Threshold) prices.Add(new Rumor(dev > 0 ? "shortage" : "glut", city, cls.Key, dev, 0));
            }
        }
        list.AddRange(prices.OrderByDescending(p => Math.Abs(p.Deviation)).ThenBy(p => p.Place, StringComparer.Ordinal)
            .ThenBy(p => p.Subject, StringComparer.Ordinal));
        return list;
    }

    private double DayHash(string key)
    {
        var h = 1469598103934665603UL ^ (ulong)Day;
        foreach (var c in key) h = (h ^ c) * 1099511628211UL;
        h ^= h >> 33; h *= 0xFF51AFD7ED558CCDUL; h ^= h >> 33;
        return (h >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>Pay for a drink at the inn and hear one event, local road hint or price.
    /// Each drink the same day tells the next one; when nothing is left the drink tells nothing new.</summary>
    public RumorResult HearRumors()
    {
        var r = Rules.Rumors;
        if (ActiveJourney is not null) return new(RumorFailure.InTransit, Array.Empty<Rumor>());
        if (Bankrupt) return new(RumorFailure.Bankrupt, Array.Empty<Rumor>());
        if (Cash < r.Fee) return new(RumorFailure.NoCash, Array.Empty<Rumor>());
        Cash -= r.Fee;
        CashBook?.Invoke("rumor", CityId, "", 1, -r.Fee);
        if (_rumorDay != Day || _rumorCity != CityId)
        {
            _rumorDay = Day; _rumorCity = CityId; _rumorIndex = 0;
            _heardRumors = null;
        }
        var pool = RumorPool();
        if (!UsesRumorTopics)
        {
            if (_rumorIndex < pool.Count) return new(RumorFailure.None, new[] { pool[_rumorIndex++] });
        }
        else
        {
            // A sale can insert a hint before any previously heard hint or price. Keep the pool's order,
            // but identify each story by its topic, not its position, price deviation or event stage.
            _heardRumors ??= new();
            foreach (var rumor in pool)
                if (_heardRumors.Add(Topic(rumor)))
                {
                    _rumorIndex = 0; // New topics are always saved as keys.
                    return new(RumorFailure.None, new[] { rumor });
                }
        }
        return new(RumorFailure.None, Array.Empty<Rumor>());
    }

    // ── encounters ─────────────────────────────────────────────────────────
    private double NextRandom()
    {
        // SplitMix64: small, deterministic and easy to save.
        var z = _rng += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 11) * (1.0 / (1UL << 53));
    }

    private void RollEncounter()
    {
        var e = Rules.Encounters;
        var leg = ActiveJourney!.Legs[_legIndex];
        var risk = _routes.Terrain(leg.Road).Risk;
        if (NextRandom() >= e.ChancePerDay.GetValueOrDefault(risk) * Market.EncounterMult(leg.A, leg.B)) return;
        var pick = NextRandom();
        var tierId = "small";
        foreach (var (id, weight) in e.TierWeights[risk])
        {
            tierId = id;
            if ((pick -= weight) < 0) break;
        }
        var tier = e.Tiers[tierId];
        var near = leg.StartOffset + LegKmElapsed <= leg.Road.Km / 2 ? leg.A : leg.B;
        if (tier.Avoids && Power >= e.AvoidRatio * tier.Power)
        {
            _events.Add(new SimEvent("monster_avoided", near, 0, 0) { Detail = tier.Name });
            return;
        }
        PendingEncounter = new Encounter(tierId, tier.Name, tier.Power, WinChance(tierId), near);
        _events.Add(new SimEvent("encounter", near, 0, 0) { Detail = tier.Name });
        if (AutoResolve) ResolveByRule();
    }

    /// <summary>
    /// Nobody chooses (offline, or a rival company's caravan). A rival company fights when its win chance is at least 50%,
    /// as since P1b: rivals have no 상행 원칙 (user decision 2026-12-10). The player's own caravan follows the monster row of
    /// its 상행 원칙 (user decision 2026-12-10, GROWTH.md 1.1): always_flee, fight_if_likely (win chance ≥ fight_min_win)
    /// or always_fight. When that means fleeing it spends the cheapest potion that covers the monster, losing neither goods
    /// nor days, and flees the ordinary way only without one (MONSTERS.md 4: the player's caravan uses potions offline too).
    /// </summary>
    private void ResolveByRule()
    {
        if (PendingEncounter is not { } enc) return;
        if (!_owner)
        {
            ResolveEncounter(enc.WinChance >= 0.5);
            return;
        }
        var fight = Policy.Monster switch
        {
            "always_fight" => true,
            "fight_if_likely" => enc.WinChance >= FightMinWin,
            _ => false,
        };
        if (!fight && FleeWithPotion()) return;
        ResolveEncounter(fight);
    }

    /// <summary>Debug/test hook (F8): meet a monster of the given tier now, if travelling.</summary>
    public bool TriggerEncounter(string tierId)
    {
        if (ActiveJourney is null || PendingEncounter is not null || !Rules.Encounters.Tiers.TryGetValue(tierId, out var tier)) return false;
        var leg = ActiveJourney.Legs[_legIndex];
        PendingEncounter = new Encounter(tierId, tier.Name, tier.Power, WinChance(tierId), leg.StartOffset + LegKmElapsed <= leg.Road.Km / 2 ? leg.A : leg.B);
        _events.Add(new SimEvent("encounter", PendingEncounter.NearCity, 0, 0) { Detail = tier.Name });
        return true;
    }

    /// <summary>Fight or flee. Fighting: win chance = power / (power + enemy).</summary>
    public bool ResolveEncounter(bool fight)
    {
        if (PendingEncounter is not { } enc) return false;
        var e = Rules.Encounters;
        var tier = e.Tiers[enc.Tier];
        PendingEncounter = null;
        if (fight)
        {
            if (NextRandom() < enc.WinChance)
            {
                var units = Math.Min(tier.Loot, Math.Max(0, Capacity - CargoCount));
                for (var i = 0; i < units; i++) AddUnit(new Lot(e.LootGood, enc.NearCity, Day, 0m));
                _events.Add(new SimEvent("fight_won", enc.NearCity, units, 0) { Detail = tier.Name });
            }
            else
            {
                var lost = LoseCargo(tier.LoseCargo);
                _stallDays += e.LoseDelayDays;
                _events.Add(new SimEvent("fight_lost", enc.NearCity, lost, 0) { Detail = tier.Name });
            }
        }
        else
        {
            var lost = LoseCargo(tier.FleeCargo);
            _stallDays += tier.FleeDays;
            _events.Add(new SimEvent("fled", enc.NearCity, lost, tier.FleeDays) { Detail = tier.Name });
        }
        UpdateTravelDaysLeft();
        return true;
    }

    private int LoseCargo(double fraction)
    {
        var count = (int)Math.Floor(CargoCount * fraction);
        for (var i = 0; i < count; i++) DropRandomUnit();
        return count;
    }

    // ── offline ────────────────────────────────────────────────────────────
    private bool _catchingUp;
    /// <summary>Run elapsed offline days with automatic rules and return an absence report.</summary>
    public OfflineReport CatchUp(double days)
    {
        days = Math.Max(0, days);
        var cashBefore = Cash;
        var cityBefore = Destination is null ? CityId : $"{CityId}→{Destination}";
        var wasAuto = AutoResolve;
        AutoResolve = true;
        Manual = false;
        ResolveByRule();          // an open monster encounter: the 상행 원칙 decides (user decision 2026-12-10)
        ResolveMeetByPolicy();    // an open meeting with a rival caravan: so does the 상행 원칙 ("원칙정한대로해")
        var wasOffline = _catchingUp;
        _catchingUp = true;
        // Scope the report to this absence; it must not repeat undrained live events or prior absences.
        List<RoadUpgrade>? changes = null;
        void Collect(RoadUpgrade road) => (changes ??= new()).Add(road);
        if (_owner && Market.Roads.Progress != null) Market.Roads.Upgraded += Collect;
        try { AdvanceTime(days); }
        finally
        {
            if (_owner && Market.Roads.Progress != null) Market.Roads.Upgraded -= Collect;
            _catchingUp = wasOffline;
            AutoResolve = wasAuto;
        }
        var counts = _events.GroupBy(e => e.Kind).ToDictionary(g => g.Key, g => g.Count());
        return new OfflineReport(days, cashBefore, Cash, cityBefore, Destination is null ? CityId : $"{CityId}→{Destination}",
            counts, Bankrupt) { RoadChanges = changes?.ToArray() ?? Array.Empty<RoadUpgrade>() };
    }

    // ── supply ────────────────────────────────────────────────────────────
    private void ConsumeFood()
    {
        _foodPortion += FoodPerMonth;
        var due = 0;
        while (_foodPortion >= Rules.Time.GameDaysPerMonth)
        {
            _foodPortion -= Rules.Time.GameDaysPerMonth;
            due++;
        }
        if (due == 0) return;
        // A caravan can carry thousands of individually priced units from one purchase.
        // Consecutive lots of one good and day share expiry, but keep their original order and costs.
        var batches = _mealBatches;
        batches.Clear();
        for (var i = 0; i < _cargo.Count; i++)
        {
            var first = _cargo[i];
            if (!IsFood(first.Good)) continue;
            var left = Remaining(first) ?? int.MaxValue;
            if (left > 0) batches.Add((left, first.Day, i, first.Units));
        }
        batches.Sort(); // soonest to spoil, then oldest purchase, then earliest in cargo
        var used = 0;
        while (due > 0 && used < batches.Count)
        {
            var batch = batches[used];
            batch.Count = Math.Min(due, batch.Count);
            due -= batch.Count;
            batches[used++] = batch;
        }
        // Remove selected prefixes from the back so all earlier indices stay valid.
        if (used > 1)
        {
            batches.RemoveRange(used, batches.Count - used);
            batches.Sort((a, b) => a.Index.CompareTo(b.Index));
        }
        for (var i = used - 1; i >= 0; i--)
        {
            RemoveUnits(batches[i].Index, batches[i].Count);
        }
        for (var i = 0; i < due; i++)
        {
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
        if (!Market.CanBuy(city, good))
        {
            // The city does not sell grain (it only consumes what comes in): eat at the inn for base grain price × inn multiplier (user decision 2026-12-04).
            var units = HungerDebt;
            var cost = (decimal)Rules.Goods[good].Base * Rules.Supply.InnMultiplier * units;
            Cash -= cost;
            CashBook?.Invoke("inn_food", city, good, units, -cost);
            if (AutoTradeRunning) RecordAutoMoney(city, new RouteMoney(Food: cost));
            HungerDebt = 0;
            Hungry = false;
            _events.Add(new SimEvent("inn_food", city, units, cost));
            return;
        }
        var bought = 0;
        var total = 0m;
        while (HungerDebt > 0 && Market.BuyStock(city, good) >= 1)
        {
            var price = (decimal)Market.BuyPriceAt(city, good, Market.BuyStock(city, good) - 1);
            Market.RemoveStock(city, good, 1);
            Cash -= price;
            total += price;
            bought++;
            HungerDebt--;
        }
        if (HungerDebt == 0) Hungry = false;
        if (bought > 0)
        {
            CashBook?.Invoke("forced_food", city, good, bought, -total);
            if (AutoTradeRunning) RecordAutoMoney(city, new RouteMoney(Food: total));
            _events.Add(new SimEvent("forced_food", city, bought, total));
        }
    }

    // ── finance ────────────────────────────────────────────────────────────
    private void ApplyFinance()
    {
        var f = Rules.Finance;
        if (Cash < 0)
        {
            var interest = Cash * MonthlyInterestRate / Rules.Time.GameDaysPerMonth;
            Cash += interest;
            CashBook?.Invoke("interest", CityId, "", 0, interest);
            NegativeDays++;
            _positiveStreak = 0;
            if (NegativeDays >= f.BankruptcyNegativeDays)
            {
                Bankrupt = true;
                StopAutoTrade();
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
        foreach (var breed in Stables.BreedsAt(CityId))
        {
            var b = t.Breeds[breed];
            if (b.Price is not { } price) continue;
            offers.Add(MakeOffer("horse", breed, $"{b.Name} (적재 {b.Pack}, 재고 {Stables.Stock(CityId, breed)})", price));
        }
        if (Rules.HasFacility(CityId, "wagon"))
            offers.Add(MakeOffer("wagon", "wagon", $"{t.Wagon.Name} (적재 {t.Wagon.Cargo}, 말 {t.Wagon.HorsesPerWagon}마리당 1대)", t.Wagon.Price));
        return offers;
    }

    private Offer MakeOffer(string kind, string id, string label, decimal price) =>
        new(kind, id, label, price, CheckPurchase(kind, id, price));

    internal PurchaseFailure CheckPurchase(string kind, string id, decimal price)
    {
        if (Bankrupt) return PurchaseFailure.Bankrupt;
        if (ActiveJourney is not null) return PurchaseFailure.InTransit;
        if (Cash < 0) return PurchaseFailure.NegativeCash;
        if (kind == "horse" && Stables.Stock(CityId, id) <= 0) return PurchaseFailure.SoldOut;
        if (kind == "horse" && _horses.Count + 1 > MaxAnimals) return PurchaseFailure.HerdLimit;
        if (kind == "wagon" && (Wagons + 1) * WagonRule.HorsesPerWagon > _horses.Count) return PurchaseFailure.NoHorses;
        if (Cash - price < 0) return PurchaseFailure.NoCash;
        return PurchaseFailure.None;
    }

    // ── P2d-1: the general store (the player's own caravan only) ─────────────
    private readonly Dictionary<string, int> _potions = new(StringComparer.Ordinal);

    /// <summary>Potions carried, by id (none for a rival company: "잡화점은 유저만의 것", user decision 2026-12-10).</summary>
    public IReadOnlyDictionary<string, int> Potions => _potions;
    public int PotionCount(string id) => _potions.GetValueOrDefault(id);

    /// <summary>The general store's shelf here (every city has one, draft): fixed prices, no stock limit. Like any purchase
    /// other than trading it needs a city, cash that is not negative and stays at 0 or more (GROWTH.md 3.2). A rival
    /// company is not served at all.</summary>
    public IReadOnlyList<Offer> PotionOffers() => !_owner || Rules.Store is not { } store ? Array.Empty<Offer>()
        : store.Potions.Select(p => MakeOffer("potion", p.Id, p.Name, p.Price)).ToList();

    /// <summary>Buys one potion: money only, it takes no cargo space and cannot be sold back (drafts).</summary>
    public PurchaseFailure BuyPotion(string id)
    {
        if (!_owner || Rules.Store?.Potions.FirstOrDefault(p => p.Id == id) is not { } potion) return PurchaseFailure.NoFacility;
        var failure = CheckPurchase("potion", id, potion.Price);
        if (failure != PurchaseFailure.None) return failure;
        Cash -= potion.Price;
        _potions[id] = _potions.GetValueOrDefault(id) + 1;
        CashBook?.Invoke("potion", CityId, id, 1, -potion.Price);
        return PurchaseFailure.None;
    }

    /// <summary>The cheapest potion carried that covers a monster of this tier (a stronger potion covers weaker monsters
    /// too, draft); null when none does.</summary>
    public Potion? CoveringPotion(string tier) => !_owner || Rules.Store is not { } store ? null
        : store.Potions.Where(p => p.Covers.Contains(tier) && _potions.GetValueOrDefault(p.Id) > 0)
            .OrderBy(p => p.Price).FirstOrDefault();

    /// <summary>"포션 쓰고 피하기": spend the cheapest potion that covers the monster met and get away losing neither goods
    /// nor days (user decision 2026-12-10, MONSTERS.md 4; no loss is a draft). False when no potion covers it.</summary>
    public bool FleeWithPotion()
    {
        if (PendingEncounter is not { } enc || CoveringPotion(enc.Tier) is not { } potion) return false;
        PendingEncounter = null;
        var left = _potions[potion.Id] - 1;
        if (left > 0) _potions[potion.Id] = left;
        else _potions.Remove(potion.Id);
        _events.Add(new SimEvent("potion_used", enc.NearCity, left, potion.Price)
            { Detail = Rules.Encounters.Tiers[enc.Tier].Name, Item = potion.Id });
        UpdateTravelDaysLeft();
        return true;
    }

    /// <summary>Debug and UI tests: carry this many potions of one kind (the player's caravan only).</summary>
    internal bool DebugSetPotions(string id, int count)
    {
        if (!_owner || Rules.Store?.Potions.Any(p => p.Id == id) != true) return false;
        if (count > 0) _potions[id] = count;
        else _potions.Remove(id);
        return true;
    }

    // ── P2d-1: the 상행 원칙 (the player's own caravan only) ─────────────────
    /// <summary>The rules before the 상행 원칙 (data without trade_policy): fight at 50% offline, let rivals pass.</summary>
    private static readonly TradePolicy BeforePolicy = new("avoid", "fight_if_likely", "ignore");

    /// <summary>The default 상행 원칙 (user decision 2026-12-10, GROWTH.md 1.1). It starts from the data's start values and
    /// the player can change it; only the player's own caravan follows it.</summary>
    public TradePolicy Policy { get; private set; }

    private double FightMinWin => Rules.PolicyRules?.FightMinWin ?? 0.5;

    public string PolicyValue(string row) => row switch
    {
        "loss" => Policy.Loss,
        "monster" => Policy.Monster,
        "rival" => Policy.Rival,
        _ => "",
    };

    /// <summary>Sets one row to one of its values. Rival companies have no 상행 원칙 (false).</summary>
    public bool SetPolicy(string row, string value)
    {
        if (!_owner || Rules.PolicyRules?.Rows.FirstOrDefault(r => r.Id == row) is not { } r || r.Values.All(v => v.Id != value))
            return false;
        Policy = row switch
        {
            "loss" => Policy with { Loss = value },
            "monster" => Policy with { Monster = value },
            "rival" => Policy with { Rival = value },
            _ => Policy,
        };
        return true;
    }

    /// <summary>The window's arrows: the value right (+1) or left (−1) of the current one. At either end the arrow wraps
    /// round to the other end when the data says so (draft), else the value stays. Returns the new value (null: no row).</summary>
    public string? CyclePolicy(string row, int step)
    {
        if (!_owner || Rules.PolicyRules is not { } rules || rules.Rows.FirstOrDefault(r => r.Id == row) is not { Values.Length: > 0 } r)
            return null;
        var ids = r.Values.Select(v => v.Id).ToList();
        var next = ids.IndexOf(PolicyValue(row)) + Math.Sign(step);
        next = rules.Wrap ? (next % ids.Count + ids.Count) % ids.Count : Math.Clamp(next, 0, ids.Count - 1);
        SetPolicy(row, ids[next]);
        return ids[next];
    }

    public PurchaseFailure Purchase(string kind, string id)
    {
        var offer = Offers().FirstOrDefault(o => o.Kind == kind && o.Id == id);
        if (offer is null) return ActiveJourney is not null ? PurchaseFailure.InTransit : PurchaseFailure.NoFacility;
        if (!offer.Allowed) return offer.Failure;
        return CompletePurchase(kind, id, offer.Price);
    }

    // Rivals enumerate valid local offers without constructing display strings.
    internal PurchaseFailure PurchaseForRival(string kind, string id, decimal price)
    {
        var failure = CheckPurchase(kind, id, price);
        return failure == PurchaseFailure.None ? CompletePurchase(kind, id, price) : failure;
    }

    private PurchaseFailure CompletePurchase(string kind, string id, decimal price)
    {
        if (kind == "horse")
        {
            if (!Stables.Take(CityId, id)) return PurchaseFailure.SoldOut;
            _horses.Add(id);
            RecountHorses();
        }
        else
            Wagons++;
        Cash -= price;
        CashBook?.Invoke(kind, CityId, id, 1, -price);
        CheckAutoTradeUnlock();
        return PurchaseFailure.None;
    }

    /// <summary>Buy the requested amount (or only the shortfall to a target); each purchase uses the usual limits.</summary>
    public (int Bought, PurchaseFailure Failure) PurchaseBatch(string kind, string id, int amount, bool matchTarget)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        if (kind != "horse" && (kind != "wagon" || id != "wagon")) return (0, PurchaseFailure.NoFacility);
        var wanted = matchTarget ? Math.Max(0, amount - OwnedTransport(kind, id)) : amount;
        for (var bought = 0; bought < wanted; bought++)
        {
            var failure = Purchase(kind, id);
            if (failure != PurchaseFailure.None) return (bought, failure);
        }
        return (wanted, PurchaseFailure.None);
    }

    public int OwnedTransport(string kind, string id) => kind == "wagon" ? Wagons : _horses.Count(h => h == id);

    // ── market memory and cargo ────────────────────────────────────────────
    private void RememberCity() => Remember(CityId);

    private void Remember(string city)
    {
        // LearnFrom shares old observations, not a reusable price buffer.
        var goods = Market.Listings(city);
        var prices = new Dictionary<string, double>(goods.Length);
        foreach (var good in goods) prices.Add(good, Market.Price(city, good));
        _memory[city] = new MarketMemory(Day, prices);
    }

    public int Quantity(string good) => _cargo.Sum(l => l.Good == good ? l.Units : 0);
    /// <summary>Units, total cost and the earliest purchase day of every good carried, in one pass over the cargo
    /// (big rival caravans carry thousands of lots).</summary>
    public Dictionary<string, CargoLine> CargoSummary() => CargoSummary(new());
    internal Dictionary<string, CargoLine> CargoSummary(Dictionary<string, CargoLine> lines)
    {
        lines.Clear();
        for (var i = 0; i < _cargo.Count;)
        {
            var good = _cargo[i].Good;
            var line = lines.GetValueOrDefault(good);
            var first = line.Units == 0 ? _cargo[i].Day : line.FirstDay;
            var cost = line.Cost;
            var units = line.Units;
            do
            {
                var lot = _cargo[i++];
                first = Math.Min(first, lot.Day);
                units += lot.Units;
                cost = lot.AddCost(cost);
            } while (i < _cargo.Count && _cargo[i].Good == good);
            lines[good] = new CargoLine(units, cost, first);
        }
        return lines;
    }
    public decimal AverageCost(string good)
    {
        var cost = 0m;
        var units = 0;
        foreach (var lot in _cargo)
        {
            if (lot.Good != good) continue;
            units += lot.Units;
            cost = lot.AddCost(cost);
        }
        return units == 0 ? 0 : cost / units;
    }

    private int? Remaining(Lot lot) => Rules.Goods[lot.Good].ShelfLifeDays is int lifetime
        ? Math.Max(0, lifetime - (Day - lot.Day)) : null;

    public int? DaysLeft(string good) => _cargo.Where(lot => lot.Good == good)
        .Select(Remaining).DefaultIfEmpty().Min();
    public int? FreshDaysLeft(string good) => _cargo.Where(lot => lot.Good == good)
        .Select(Remaining).Where(days => days > 0).Min();
    public int ExpiredCount(string good) => _cargo.Sum(l => l.Good == good && Remaining(l) == 0 ? l.Units : 0);

    // ── trade ──────────────────────────────────────────────────────────────
    // Zero requests the maximum executable amount. Positive quantities are all-or-nothing.
    // allowLoss: food may be sold below what it cost (user decision 2026-12-10: under the 손실 허용 policy, a manual route's
    // sale order and a sale in the market). Off by default: then food is never sold at a loss in ordinary times.
    public TradeQuote Quote(string good, bool buy, int units, bool allowLoss = false, bool protectOtherGoods = false) =>
        Plan(good, buy, units, allowLoss, protectOtherGoods, false, out _);

    public TradeQuote Trade(string good, bool buy, int units, bool allowLoss = false, bool protectOtherGoods = false) =>
        ExecuteTrade(good, buy, units, allowLoss, protectOtherGoods, null);

    private TradeQuote ExecuteTrade(string good, bool buy, int units, bool allowLoss, bool protectOtherGoods, string? waypoint)
    {
        _purchase.Clear();
        _sale.Clear();
        var quote = Plan(good, buy, units, allowLoss, protectOtherGoods, true, out var lossOk, waypoint);
        if (!quote.Allowed) return quote;
        var city = waypoint ?? CityId;
        if (buy)
        {
            Market.RemoveStock(city, good, quote.Units);
            StorePurchase(city, good, lossOk);
            Cash -= quote.Total;
            CashBook?.Invoke("buy", city, good, quote.Units, -quote.Total);
            if (IsFood(good)) FoodGauge[city] = Math.Max(0, FoodGauge.GetValueOrDefault(city) - quote.Units);
        }
        else
        {
            var publicUnits = Market.AddStock(CityId, good, quote.Units);
            if (_owner && publicUnits < quote.Units)
                Market.RecordWorkshopDelivery(CityId, good, quote.Units - publicUnits);
            SettleSale(good, publicUnits);
            _sale.Clear();
            Cash += quote.Total;
            CashBook?.Invoke("sell", CityId, good, quote.Units, quote.Total);
        }
        Remember(city);
        return quote;
    }


    /// <summary>Merit only from selling goods carried from another city (Fable fix A(2)), for <paramref name="units"/>
    /// units of one good from one origin.</summary>
    private void RecordMerit(string good, string origin, int units)
    {
        var m = Rules.Merit;
        var km = _routes.ShortestKm(origin, CityId);
        var merit = Rules.Goods[good].Base * Math.Clamp(km / m.RefKm, 0, m.DistCap);
        if (merit <= 0) return;
        var cls = Rules.Goods[good].Class;
        SkillXp[cls] = SkillXp.GetValueOrDefault(cls) + merit * units;
        Invest[CityId] = Invest.GetValueOrDefault(CityId) + merit * m.InvestSplit.SellCity * units;
        Invest[origin] = Invest.GetValueOrDefault(origin) + merit * m.InvestSplit.OriginCity * units;

    }

    private TradeQuote Plan(string good, bool buy, int units, bool allowLoss, bool protectOtherGoods, bool commit,
        out bool lossOkHere, string? waypoint = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(units);
        lossOkHere = false;
        if (Bankrupt) return new(0, 0, TradeFailure.Bankrupt);
        // A private food purchase at a crossing is not a stop: keep CityId and the active plan intact.
        if (waypoint is null ? Destination is not null :
            !AutoTradeRunning || !buy || !IsFood(good) || _legIndex == 0 || ActiveJourney?.Legs[_legIndex].A != waypoint)
            return new(0, 0, TradeFailure.InTransit);
        var city = waypoint ?? CityId;
        // Cities buy goods they do not request too, only cheaper; those cannot be bought there (user decision 2026-12-04).
        // A city sells only what it produces; it buys anything, asked-for goods dearer (user decisions 2026-12-04).
        if (buy && !Market.CanBuy(city, good))
            return new(0, 0, Market.HasListing(city, good) ? TradeFailure.NotSold : TradeFailure.NoListing);
        if (!buy && !Market.CanSell(city, good)) return new(0, 0, TradeFailure.NoListing);

        var stock = buy ? Market.BuyStock(city, good) : Market.SellStock(city, good);
        var curve = buy ? Market.BuyCurve(city, good) : Market.SellCurve(city, good);   // lookups once per trade
        var life = Rules.Goods[good].ShelfLifeDays;
        var events = Market.ActiveEvents.Count != 0;
        Dictionary<string, bool>? eventFrom = null;
        bool EventFrom(string origin)
        {
            if (!events) return false;
            eventFrom ??= new();
            return eventFrom.TryGetValue(origin, out var on) ? on : eventFrom[origin] = EventIn(Rules.Cities[origin].Realm);
        }
        var food = IsFood(good);
        // A trade dispute doubles the country's customs for foreigners (national event, draft).
        var t = IsForeign(city) ? Rules.ForeignTrade.Tariff * (decimal)Market.TariffMult(Rules.Cities[city].Realm) : 0m;
        var tariff = buy ? 1 + t : 1 - t;   // foreign cities charge customs both ways (draft)
        var total = 0m;
        var failure = TradeFailure.None;
        // Fixed for the whole trade (hoisted out of the per-unit loop; big rival caravans trade thousands of units).
        var here = Rules.Cities[city];
        var eventNow = events && EventIn(here.Realm);
        lossOkHere = here.Capital || eventNow;
        var room = buy ? Capacity - CargoCount : 0;   // counted once, not once per unit
        var skipped = TradeFailure.NoCargo;
        var nextLot = 0;
        var picked = 0;
        var count = 0;
        var cost = 0m;
        while (units == 0 || count < units)
        {
            // Quote each unit against its resulting stock, including the prior fills.
            var nextStock = stock + (buy ? -1 : 1);
            var raw = (decimal)curve(nextStock);
            var price = raw * tariff;
            if (buy)
            {
                // Goods may be bought on credit without limit (cash may go negative).
                if (nextStock < 0) { failure = TradeFailure.NoStock; break; }
                if (count >= room) { failure = TradeFailure.NoSpace; break; }
                if (commit) _purchase.Add(new UnitPrice(price, price - raw));
            }
            else
            {
                // Lots are appended in purchase order. Skip expired or loss-making lots.
                // Loss is judged before taxes: customs on either side do not count (user decision 2026-12-04).
                // Food is never sold at a loss in ordinary times (user decision 2026-12-04). Exceptions: resale where it
                // was bought, bought in the capital, and any national event — one on now where it is sold or where it
                // was bought, or one that was on when it was bought. Since 2026-12-10 the seller may also allow the loss
                // (allowLoss: the 손실 허용 policy, a manual sale order, a sale in the market the player confirmed).
                // The scan only moves forward: lots passed over stay unsellable because the price only falls as the
                // city's stock rises (one pass instead of rescanning and shifting the list for every unit).
                // Retain the failure for unsold matching lots: any fresh refusal takes precedence over expiry.
                var selected = false;
                while (nextLot < _cargo.Count)
                {
                    var l = _cargo[nextLot];
                    if (l.Good != good) { nextLot++; continue; }
                    if (life is int days && Day - l.Day >= days)
                    {
                        nextLot++;
                        if (skipped == TradeFailure.NoCargo) skipped = TradeFailure.Expired;
                        continue;
                    }
                    var unit = l.Price(picked);
                    var allowed = allowLoss || (food
                        ? l.Origin == CityId || l.LossOk || eventNow || EventFrom(l.Origin) || raw >= unit.Cost - unit.Tax
                        : !protectOtherGoods || raw >= unit.Cost - unit.Tax);
                    if (allowed)
                    {
                        cost += unit.Cost;
                        if (commit) _sale.Add((nextLot, picked));
                        selected = true;
                    }
                    if (++picked == l.Units) { nextLot++; picked = 0; }
                    if (selected) break;
                    skipped = TradeFailure.Loss;
                }
                if (!selected) { failure = skipped; break; }
            }
            count++;
            total += price;
            stock = nextStock;
        }
        if (count == 0 || (units > 0 && count != units)) return new(0, 0, failure);
        return new(count, total, TradeFailure.None) { Cost = buy ? total : cost };
    }
}