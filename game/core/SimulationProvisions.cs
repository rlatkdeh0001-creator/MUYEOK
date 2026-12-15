namespace Muyeok.Core;

public sealed partial class Simulation
{
    private bool StocksFood(string city) => !Market.FoodForSale(city).IsEmpty;

    // Stops passed before the purchase, not before consumption. A waypoint cannot unload freight.
    private readonly record struct ProvisionSpan(int Units, int StopsPassed);

    private ProvisionSpan[] DepartureNeeds(Journey? nextPath)
    {
        // Even consecutive visits to the same city must protect the first real departure.
        var skipped = 0;
        var to = (_autoCursor + 1) % _autoStops.Count;
        while (_autoStops[to].City == CityId)
        {
            if (to == _autoCursor) throw new InvalidDataException("Auto route has no distinct destination");
            skipped++;
            to = (to + 1) % _autoStops.Count;
        }
        var path = nextPath ?? FindRoute(_autoStops[to].City);
        if (path is null) return [default];
        if (Rules.AutoTrade!.ProvisionPaddingDays is null)
        {
            // Historical input predates waypoint supply (in particular the v3 test-30 contract).
            if (nextPath is null && StocksFood(CityId)) return [default];
            var days = EstimateDays(path);
            return [new(FoodTarget(StocksFood(path.Destination) ? days : 2 * days), 0)];
        }
        return ProvisionSpans(path.Legs, to, skipped).ToArray();
    }

    private bool AllowsFood(AutoStop? stop, string good) => stop is null || AutoMode == "manual" ||
        stop.Priority.GetValueOrDefault(good, Rules.AutoTrade!.DefaultPriority) != "forbid";

    private bool HasLocalSupply(AutoStop stop, int target)
    {
        // Restock subtracts food on hand. Quote the full replacement without counting sale proceeds or freed slots.
        return target <= Capacity - CargoCount &&
            Restock(FoodCarried + target, stop, action: ProvisionAction.LocalQuote).Units == target;
    }

    private bool OffersFood(string city, AutoStop? stop)
    {
        // Only the list of goods is known in advance. No remote stock or price queries.
        foreach (var good in Market.FoodForSale(city))
            if (AllowsFood(stop, good)) return true;
        return false;
    }

    // The first span sets today's purchase. Keep looking through scheduled sellers: freight can
    // stay aboard. Finish the last span even if it crosses the loop's starting city.
    private IEnumerable<ProvisionSpan> ProvisionSpans(IEnumerable<Route> roads, int to, int skipped = 0)
    {
        var padding = Rules.AutoTrade!.ProvisionPaddingDays!.Value;
        int Units(double days) => (int)Math.Min(Capacity, Math.Ceiling(FoodPerMonth * (days + padding) / Rules.Time.GameDaysPerMonth));
        var days = 0.0;
        var purchaseAt = 0;
        var count = _autoStops.Count;
        for (var step = skipped; step < 2 * count; step++)
        {
            var stop = _autoStops[to];
            foreach (var road in roads)
            {
                days += EstimateDays(road);
                if (road.B == stop.City || !OffersFood(road.B, null)) continue;
                yield return new(Units(days), purchaseAt);
                if (step >= count) yield break;
                purchaseAt = step;
                days = 0;
            }
            if (OffersFood(stop.City, stop))
            {
                if (days > 0) yield return new(Units(days), purchaseAt);
                if (step + 1 >= count) yield break;
                purchaseAt = step + 1;
                days = 0;
            }
            to = (to + 1) % _autoStops.Count;
            roads = RouteBetween(stop.City, _autoStops[to].City)?.Legs ?? [];
        }
        // No future seller: do not sell the last edible cargo.
        yield return new(Capacity, 0);
    }

    private int ManualLoadLimit(string good, int ordered, int meals, ProvisionSpan[] spans)
    {
        var limit = Math.Min(ordered, Capacity - CargoCount - meals);
        if (limit <= 0 || spans.Length == 1) return limit;

        // Allow explicit unloads only for goods that cannot expire. Include earlier orders in
        // the same stop, and never credit the same quantity twice at successive sale stops.
        var freight = CargoSummary().ToDictionary(p => p.Key, p => p.Value.Units);
        freight[good] = freight.GetValueOrDefault(good) + limit;
        var space = Capacity - CargoCount + FoodCarried;
        var visited = 0;
        foreach (var span in spans.Skip(1))
        {
            while (visited < span.StopsPassed)
            {
                visited++;
                var stop = _autoStops[(_autoCursor + visited) % _autoStops.Count];
                foreach (var (item, order) in stop.Orders)
                {
                    if (order.Sell == 0 || IsFood(item) || Rules.Goods[item].ShelfLifeDays.HasValue ||
                        !freight.TryGetValue(item, out var held) || !Market.CanSell(stop.City, item)) continue;
                    var sold = order.Sell < 0 ? held : Math.Min(held, order.Sell);
                    freight[item] -= sold;
                    space += sold;
                }
            }
            limit = Math.Min(limit, space - span.Units);
        }
        return Math.Max(0, limit);
    }

    private void RefillAtWaypoint(string city, TravelPlan journey)
    {
        if (!OffersFood(city, null)) return;
        var target = ProvisionSpans(journey.Legs.Skip(_legIndex).Select(l => l.Road), _autoCursor).First().Units;
        Restock(target, null, city);
    }

    private enum ProvisionAction { Buy, LocalQuote, DepartureBudget }

    // A later stop in this city may lift a ban before the first physical departure. Budget
    // its slots and cash now, but execute each purchase only at the stop that allows it.
    private IEnumerable<string> ProvisionOptions(string city, AutoStop? stop, ProvisionAction action)
    {
        var remaining = Market.FoodForSale(city).ToArray();
        for (var step = 0; remaining.Length > 0; step++)
        {
            foreach (var good in remaining.Where(g => AllowsFood(stop, g)).OrderBy(g => Market.BuyPrice(city, g)))
                yield return good;
            if (action != ProvisionAction.DepartureBudget || Rules.AutoTrade!.ProvisionPaddingDays is null ||
                step + 1 >= _autoStops.Count) yield break;
            var next = _autoStops[(_autoCursor + step + 1) % _autoStops.Count];
            if (next.City != city) yield break;
            // Shared producer stock: each good can contribute only once to the quote.
            remaining = remaining.Where(g => !AllowsFood(stop, g)).ToArray();
            stop = next;
        }
    }

    // Reserve the cash before trading; purchases for resale may themselves cover some or all meals.
    private (int Units, decimal Total) Restock(int target, AutoStop? stop, string? waypoint = null,
        ProvisionAction action = ProvisionAction.Buy)
    {
        var city = waypoint ?? CityId;
        var need = Math.Min(target - FoodCarried, Capacity - CargoCount);
        if (need <= 0 || Cash <= 0) return default;
        var budget = Cash;
        var units = 0;
        var cost = 0m;
        foreach (var good in ProvisionOptions(city, stop, action))
        {
            var result = BuyForRoute(good, need - units, budget - cost, true, waypoint, action != ProvisionAction.Buy);
            units += result.Units;
            cost += result.Total;
            if (units == need || Rules.AutoTrade!.ProvisionPaddingDays is null) break;
        }
        return (units, cost);
    }
}