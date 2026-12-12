namespace Muyeok.Core;

public sealed partial class Market
{
    private readonly Dictionary<(string City, string Good), Stockpile> _inputs = new();
    private readonly Dictionary<string, WorkshopPlan> _workshops = new();
    private sealed record WorkshopPlan(Stockpile[] Products, Stockpile[] Households, Conversion[] Order);
    private sealed record Conversion(Stockpile Product, Stockpile? Local, Stockpile Imports, double Ratio);

    private void BuildWorkshops(string city, Dictionary<string, Stockpile> built)
    {
        if (_balance.Processing.Count == 0) return;
        var products = built.Values.Where(s => s.Producer).ToDictionary(s => s.Good);
        var recipes = _balance.Processing.Where(p => products.ContainsKey(p.Key)).ToDictionary();
        if (recipes.Count == 0) return;
        foreach (var (good, formula) in recipes)
        {
            if (!double.IsFinite(formula.UnitsPerOutput) || formula.UnitsPerOutput <= 0 || !_balance.Goods.ContainsKey(formula.Input))
                throw new InvalidDataException($"Invalid workshop recipe for {good}");
            products[good].Processed = true;
            products[good].Stock = products[good].Made = 0;
        }
        foreach (var batch in recipes.GroupBy(p => p.Value.Input))
        {
            var input = batch.Key;
            var demand = batch.Sum(p => products[p.Key].Daily * p.Value.UnitsPerOutput);
            var good = _balance.Goods[input];
            var stock = new Stockpile(city, 0, _rules.TargetDays * demand, good.Base, _rules.ForClass(good.Class), demand,
                false, false, good.Class, _balance.Cities[city].Realm, input) { Stock = 0, Workshop = true };
            _inputs.Add((city, input), stock);
            _side.Remove((city, input));
            built.Remove("S|" + input);
            built["W|" + input] = stock;
        }

        var order = new List<Conversion>();
        var visit = new HashSet<string>();
        var ready = new HashSet<string>();
        void Add(string good)
        {
            if (ready.Contains(good) || !recipes.TryGetValue(good, out var recipe)) return;
            if (!visit.Add(good)) throw new InvalidDataException($"Workshop cycle at {city}/{good}");
            Add(recipe.Input);
            order.Add(new Conversion(products[good], products.GetValueOrDefault(recipe.Input), _inputs[(city, recipe.Input)], recipe.UnitsPerOutput));
            visit.Remove(good);
            ready.Add(good);
        }
        foreach (var good in recipes.Keys) Add(good);
        _workshops[city] = new(products.Values.ToArray(), built.Values.Where(s => s.IsPool).ToArray(), order.ToArray());
    }

    private void PrepareProduction()
    {
        foreach (var plan in _workshops.Values)
        {
            foreach (var s in plan.Households) s.EffectiveNet = -s.Daily;
            foreach (var s in plan.Products) { s.Made = s.Processed ? 0 : s.Daily; s.Used = 0; }
            // Local production (including this day's upstream output) is used before dedicated workshop imports.
            foreach (var recipe in plan.Order)
            {
                var target = recipe.Product.Daily * recipe.Ratio;
                var own = recipe.Local is { } local ? Math.Min(target, Math.Max(0, local.Stock + local.Made - local.Used)) : 0;
                if (recipe.Local is { } p) p.Used += own;
                var imported = Math.Min(target - own, recipe.Imports.Stock);
                recipe.Imports.Stock -= imported;
                recipe.Product.Made = (own + imported) / recipe.Ratio;
            }
            foreach (var s in plan.Products)
            {
                // Existing finished goods still serve the town if today's input delivery stops.
                var household = Math.Min(s.Household, Math.Max(0, s.Stock + s.Made - s.Used));
                s.EffectiveNet = s.Made - household;
                if (s.Pool is { } pool) pool.EffectiveNet += household;
            }
        }
    }

    public double LastProduction(string city, string good) => _producers.GetValueOrDefault((city, good))?.Made ?? 0;
    public bool IsWorkshopInput(string city, string good) => _inputs.ContainsKey((city, good));
    private Stockpile? HouseholdFor(string city, string good) => _balance.Population.GroupOf(good) is { } group
        ? _pools.GetValueOrDefault((city, group)) : null;
    private static double WorkshopRoom(Stockpile warehouse) => Math.Floor(Math.Max(0, warehouse.Target - warehouse.Stock));
    internal double WorkshopDemand(string city, string good) => _inputs.GetValueOrDefault((city, good))?.Daily ?? 0;
    internal double WorkshopShortage(string city, string good) => _inputs.TryGetValue((city, good), out var s) ? Math.Max(0, s.Target - s.Stock) : 0;
    internal double WorkshopFulfillment(string city, string good) => _inputs.TryGetValue((city, good), out var s) ? Math.Min(1, s.Stock / s.Target) : 1;
}
