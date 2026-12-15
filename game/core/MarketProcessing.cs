namespace Muyeok.Core;

public sealed partial class Market
{
    private readonly Dictionary<(string City, string Good), Stockpile> _inputs = new();
    private readonly Dictionary<string, WorkshopPlan> _workshops = new();
    private sealed record WorkshopPlan(Stockpile[] Products, Stockpile[] Households, Conversion[] Order);
    private sealed record Conversion(Stockpile Product, Supply[] Inputs);
    private sealed record Supply(Stockpile? Local, Stockpile Imports, double Ratio)
    {
        private double Own => Local is null ? 0 : Math.Max(0, Local.Stock + Local.Made - Local.Used);
        public double Capacity => (Own + Imports.Stock) / Ratio;

        public double Take(double quantity)
        {
            var target = quantity * Ratio;
            var own = Math.Min(target, Own);
            if (Local != null) Local.Used += own;
            var imported = Math.Min(target - own, Imports.Stock);
            Imports.Stock -= imported;
            return (own + imported) / Ratio;
        }
    }

    private void BuildWorkshops(string city, Dictionary<string, Stockpile> built)
    {
        if (_balance.Processing.Count == 0) return;
        var products = built.Values.Where(s => s.Producer).ToDictionary(s => s.Good);
        var recipes = _balance.Processing.Where(p => products.ContainsKey(p.Key)).ToDictionary();
        if (recipes.Count == 0) return;
        var demands = new Dictionary<string, double>();
        foreach (var (good, formula) in recipes)
        {
            var seen = new HashSet<string>();
            if (formula.Inputs.Length == 0) throw new InvalidDataException($"Missing inputs for {good}");
            foreach (var item in formula.Inputs)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Input) || !_balance.Goods.ContainsKey(item.Input) ||
                    !seen.Add(item.Input) || !double.IsFinite(item.UnitsPerOutput) || item.UnitsPerOutput <= 0)
                    throw new InvalidDataException($"Invalid workshop recipe for {good}");
                demands[item.Input] = demands.GetValueOrDefault(item.Input) + products[good].Daily * item.UnitsPerOutput;
            }
            products[good].Processed = true;
            products[good].Stock = products[good].Made = 0;
        }
        foreach (var (input, demand) in demands)
        {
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
            foreach (var item in recipe.Inputs) Add(item.Input);
            order.Add(new Conversion(products[good], recipe.Inputs.Select(i =>
                new Supply(products.GetValueOrDefault(i.Input), _inputs[(city, i.Input)], i.UnitsPerOutput)).ToArray()));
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
                var quantity = recipe.Product.Daily;
                if (recipe.Inputs.Length == 1)
                {
                    // Preserve the exact multiply, subtract and divide order for the original chains.
                    recipe.Product.Made = recipe.Inputs[0].Take(quantity);
                    continue;
                }
                // Read all limits before debiting anything. Scarcity must not destroy the other material.
                foreach (var input in recipe.Inputs) quantity = Math.Min(quantity, input.Capacity);
                foreach (var input in recipe.Inputs) input.Take(quantity);
                recipe.Product.Made = quantity;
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
