namespace Muyeok.Core;

/// <summary>A rival company as written in the data (who it is, how it spends).</summary>
public sealed record RivalBase(string Id, [property: System.Text.Json.Serialization.JsonPropertyName("ko")] string Name,
    string StartCity, decimal Reserve, double Ambition);
/// <summary>A difficulty level (user decision 2026-12-10: growth depends on difficulty; the top level grows exactly
/// like the player — same starting cash, no growth limits). 0 = no limit; null starting cash = the player's.</summary>
public sealed record RivalLevel([property: System.Text.Json.Serialization.JsonPropertyName("ko")] string Name, decimal? StartingCash,
    double PriceError, int GrowEveryDays, int MaxHorsesPerGrow, int MaxAnimals);
/// <summary>One AI company at the chosen difficulty.</summary>
public sealed record RivalRules(string Id, string Name, string StartCity, decimal StartingCash, double PriceError,
    decimal Reserve, double Ambition, int GrowEveryDays = 0, int MaxHorsesPerGrow = 0, int MaxAnimals = 0);

/// <summary>
/// A rival company (P2). It is a full <see cref="Simulation"/> on the same market, stables and rules as the player
/// (RIVALS.md: "same rules, same market"), driven by a simple merchant brain:
/// sell what pays → grow the caravan only while trips pay for the extra mouths → pick the best "buy here, sell there"
/// trip by profit per day, reading prices with an error (difficulty) → take food for the road → travel. With nothing
/// worth carrying it moves to the most promising city. Encounters are resolved automatically. A rival goes bankrupt by
/// the same rule as the player.
/// </summary>
public sealed class RivalCompany
{
    private ulong _rng;
    private decimal _tripStartCash;
    private int _tripStartDay = -1;
    private bool _lastTripFull;
    private int _lastGrowDay = -1_000_000;
    /// <summary>Profit per day of recent trips (moving average), used to decide whether to grow.</summary>
    public double ProfitPerDay { get; private set; }

    internal RivalCompany(RivalRules rules, Simulation sim, ulong seed)
    {
        Data = rules;
        Sim = sim;
        _rng = seed == 0 ? 1 : seed;
    }

    public RivalRules Data { get; }
    public string Id => Data.Id;
    public string Name => Data.Name;
    public Simulation Sim { get; }
    public bool Bankrupt => Sim.Bankrupt;
    internal ulong RngState { get => _rng; set => _rng = value; }

    internal RivalMind Mind
    {
        get => new(_tripStartCash, _tripStartDay, _lastTripFull, ProfitPerDay, _lastGrowDay);
        set
        {
            _tripStartCash = value.TripStartCash; _tripStartDay = value.TripStartDay; _lastTripFull = value.LastTripFull;
            ProfitPerDay = value.ProfitPerDay; _lastGrowDay = value.LastGrowDay;
        }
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

    /// <summary>One decision step; called once a day after the rival's own day has run.</summary>
    public void Act()
    {
        if (Sim.Bankrupt || Sim.Destination is not null || Sim.PendingEncounter is not null) return;
        SellWhatPays();
        if (_tripStartDay >= 0)
        {
            var days = Math.Max(1, Sim.Day - _tripStartDay);
            var profit = (double)(Sim.Cash - _tripStartCash) / days;
            ProfitPerDay = ProfitPerDay == 0 ? profit : ProfitPerDay * 0.7 + profit * 0.3;
            _tripStartDay = -1;
        }
        Grow();
        _tripStartCash = Sim.Cash;
        _tripStartDay = Sim.Day;
        if (!PlanTrip()) Relocate();
    }

    // ── selling ────────────────────────────────────────────────────────────
    private void SellWhatPays()
    {
        foreach (var good in Sim.Rules.Goods.Keys.Where(g => Sim.Quantity(g) > 0).ToList())
        {
            var quote = Sim.Quote(good, false, 0);
            if (!quote.Allowed) continue;
            // Keep goods that would sell under cost unless they have been carried a long time.
            if (quote.Average >= Sim.AverageCost(good) * 0.97m || Sim.OldestLotAge(good) > 45)
                Sim.Trade(good, false, 0);
        }
    }

    // ── growing the caravan ────────────────────────────────────────────────
    /// <summary>Grow only when the last trip filled the caravan and trips pay well over the extra food and wages,
    /// keeping three months of food and wages in hand. Wagons first (no food), then horses with the best carry per coin.
    /// Pace by difficulty (draft; the top level has no limit, user decision 2026-12-10): one wagon and
    /// <see cref="RivalRules.MaxHorsesPerGrow"/> horses every <see cref="RivalRules.GrowEveryDays"/> days.</summary>
    private void Grow()
    {
        if (!_lastTripFull || Sim.Cash <= Data.Reserve || Sim.Day - _lastGrowDay < Data.GrowEveryDays) return;
        var grain = Sim.Rules.Goods.Values.Where(g => Sim.Rules.FoodRule.Classes.Contains(g.Class)).Select(g => (decimal)g.Base).DefaultIfEmpty(10).Min();
        var foodPerDay = Sim.FoodPerMonth / (decimal)Sim.Rules.Time.GameDaysPerMonth * grain * 1.5m;
        var wagesPerDay = Sim.UpkeepPerMonth / Sim.Rules.Time.GameDaysPerMonth;
        var perCapacityDay = (decimal)ProfitPerDay / Math.Max(1, Sim.Capacity);
        var keep = Data.Reserve + (foodPerDay + wagesPerDay) * 90;
        var budget = (Sim.Cash - keep) * (decimal)Data.Ambition;
        if (budget <= 0 || perCapacityDay <= 0) return;
        var bought = 0;
        var wagonLimit = Data.MaxHorsesPerGrow > 0 ? 1 : int.MaxValue;
        var wagon = Sim.Offers().FirstOrDefault(o => o.Kind == "wagon");
        for (var w = 0; w < wagonLimit && wagon is { Allowed: true } && budget >= wagon.Price &&
             Sim.Purchase("wagon", "wagon") == PurchaseFailure.None; w++)
        {
            budget -= wagon.Price;
            bought++;
            wagon = Sim.Offers().FirstOrDefault(o => o.Kind == "wagon");
        }
        // A horse eats 2 food a month and adds to the wages (one hand per 10 animals): worth it only if its carry
        // earns at least twice that.
        var horses = 0;
        var crew = Sim.Rules.Crew;
        var horseFood = Sim.Rules.Supply.PerHorseMonth / (decimal)Sim.Rules.Time.GameDaysPerMonth * grain * 1.5m
            + crew.WageMonth / crew.AnimalsPerHand / Sim.Rules.Time.GameDaysPerMonth;
        foreach (var offer in Sim.Offers().Where(o => o.Kind == "horse" && o.Allowed)
                     .OrderByDescending(o => Sim.Rules.Transport.Breeds[o.Id].Pack / (double)o.Price))
        {
            if (perCapacityDay * Sim.Rules.Transport.Breeds[offer.Id].Pack < horseFood * 2) continue;
            while ((Data.MaxHorsesPerGrow <= 0 || horses < Data.MaxHorsesPerGrow) && budget >= offer.Price && Sim.Animals < Sim.FreeAnimals &&
                   (Data.MaxAnimals <= 0 || Sim.Animals < Data.MaxAnimals) &&
                   Sim.Purchase("horse", offer.Id) == PurchaseFailure.None)
            {
                budget -= offer.Price;
                horses++;
                bought++;
            }
        }
        if (bought > 0) _lastGrowDay = Sim.Day;
    }

    // ── choosing a trip ────────────────────────────────────────────────────
    private sealed record Plan(string Good, string Destination, int Units, double Score);

    private bool PlanTrip()
    {
        var best = BestPlanFrom(Sim.CityId, error: true);
        if (best is null) return false;
        var route = Sim.RouteBetween(Sim.CityId, best.Destination);
        var days = route is null ? 0 : route.TotalKm / (Sim.Rules.Travel.BaseKmPerDay * Math.Max(0.01, Sim.SpeedForEstimate));
        var food = ProvisionFor(days);
        var units = Math.Min(best.Units, Sim.Capacity - Sim.CargoCount);
        _lastTripFull = units >= Sim.Capacity - Sim.CargoCount - 1 && units > 0;
        while (units > 0 && Sim.Trade(best.Good, true, units).Units == 0) units = units * 3 / 4;
        if (units <= 0 && food == 0) return false;
        return Sim.BeginTravel(best.Destination);
    }

    /// <summary>Take the road's food along where the city sells food (cheaper than inns at 3×).</summary>
    private int ProvisionFor(double days)
    {
        var need = (int)Math.Ceiling(Sim.FoodPerMonth * (days + 2) / Sim.Rules.Time.GameDaysPerMonth) - Sim.FoodCarried;
        if (need <= 0) return 0;
        var food = Sim.Rules.Goods.Where(g => Sim.Rules.FoodRule.Classes.Contains(g.Value.Class) && Sim.Market.CanBuy(Sim.CityId, g.Key))
            .OrderBy(g => Sim.Market.BuyPrice(Sim.CityId, g.Key)).Select(g => g.Key).FirstOrDefault();
        if (food is null) return 0;
        need = Math.Min(need, Sim.Capacity - Sim.CargoCount);
        while (need > 0 && Sim.Trade(food, true, need).Units == 0) need /= 2;
        return need;
    }

    private Plan? BestPlanFrom(string here, bool error)
    {
        var m = Sim.Market;
        var rules = Sim.Rules;
        var free = Sim.Capacity - Sim.CargoCount;
        var cash = (double)(Sim.Cash - Data.Reserve);
        if (free <= 0 || cash <= 0) return null;
        var foreignHere = rules.Cities[here].Foreign ? (double)rules.ForeignTrade.Tariff * m.TariffMult(rules.Cities[here].Realm) : 0;
        Plan? best = null;
        foreach (var good in rules.Goods.Keys.Where(g => m.CanBuy(here, g)))
        {
            var buyStock = m.BuyStock(here, good);
            var food = rules.FoodRule.Classes.Contains(rules.Goods[good].Class);
            foreach (var dest in rules.Cities.Keys.Where(c => c != here && m.CanSell(c, good)))
            {
                var route = Sim.RouteBetween(here, dest);
                if (route is null) continue;
                var days = route.TotalKm / (rules.Travel.BaseKmPerDay * Math.Max(0.01, Sim.SpeedForEstimate));
                var foreignThere = rules.Cities[dest].Foreign ? (double)rules.ForeignTrade.Tariff * m.TariffMult(rules.Cities[dest].Realm) : 0;
                var seen = error ? 1 + Data.PriceError * Gaussian() : 1;
                // Largest lot that still pays at the margin (both markets move as units are added).
                var sellStock = m.SellStock(dest, good);
                var units = 0; double profit = 0, spent = 0;
                // Big caravans add units in chunks (priced at the chunk's last unit, so never optimistic) and halve the
                // chunk at the margin: the cost stays ~log(capacity) instead of one price check per unit.
                var step = Math.Max(1, free / 32);
                var most = (int)Math.Min(free, Math.Floor(buyStock));
                while (units < most)
                {
                    var n = Math.Min(step, most - units);
                    var buy = m.BuyPriceAt(here, good, buyStock - units - n) * (1 + foreignHere);
                    var sell = m.SellPriceAt(dest, good, sellStock + units + n) * (1 - foreignThere) * seen;
                    if (sell - buy <= buy * 0.05 || spent + buy * n > cash || (food && sell < buy))
                    {
                        if (step == 1) break;
                        step /= 2;
                        continue;
                    }
                    profit += (sell - buy) * n; spent += buy * n; units += n;
                }
                if (units == 0) continue;
                var score = profit / (days + 0.5);
                if (best is null || score > best.Score) best = new Plan(good, dest, units, score);
            }
        }
        return best;
    }

    /// <summary>Nothing worth carrying from here: go empty to the city with the best trip from there.</summary>
    private void Relocate()
    {
        string? target = null; double bestScore = 0;
        foreach (var city in Sim.Rules.Cities.Keys.Where(c => c != Sim.CityId))
        {
            var route = Sim.RouteBetween(Sim.CityId, city);
            if (route is null || BestPlanFrom(city, error: true) is not { } plan) continue;
            var reach = route.TotalKm / (Sim.Rules.Travel.BaseKmPerDay * Math.Max(0.01, Sim.SpeedForEstimate));
            var score = plan.Score / (1 + reach / 10);
            if (score > bestScore) { bestScore = score; target = city; }
        }
        if (target is not null) Sim.BeginTravel(target);
    }
}
