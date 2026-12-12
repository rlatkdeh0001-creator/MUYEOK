using System.Text.Json;
using Muyeok.Core;

internal static class ExpansionTest
{
    public static void Workshop(Balance live)
    {
        // Disable NPC deliveries to isolate player sales, using the real recipes, cities and transaction API.
        var rules = live with { PriceModel = live.PriceModel with { WarmupDays = 0, Noise = null, Events = null },
            Rivals = [], Population = live.Population with { Growth = null } };
        foreach (var (city, input, output) in new (string, string, string)[] {
            ("tiel", "wool", "cloth"), ("tiel", "wood", "craft"), ("kornfeld", "meat", "sausage"),
            ("lamarche", "iron_ore", "sword"), ("eisenburg", "iron_ore", "iron"),
            ("weidenfeld", "livestock", "meat"), ("sandburg", "barley", "beer") })
        {
            var sim = new Simulation(rules, city, 259);
            foreach (var r in rules.Routes.Where(r => r.A == city || r.B == city)) sim.Market.SetRoadState(r.A, r.B, "blocked");
            var market = sim.Market;
            var capacity = market.DailyProduction(city, output);
            if (capacity <= 0) throw new Exception($"Missing producer {city}/{output}");
            var local = market.DailyProduction(city, input) > 0;
            market.AdvanceDay();
            var made = market.ExportStock();
            var key = $"W|{city}|{input}";
            if (!made.TryGetValue(key, out var raw) || raw != 0 || market.LastProduction(city, output) != (local ? capacity : 0))
                throw new Exception($"{city}/{output}: only local input should work with an empty workshop and closed roads");
            if (local) continue;
            var wanted = Math.Max(1, (int)Math.Floor(capacity / 2));
            var state = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
            state.Cargo.AddRange(Enumerable.Repeat(new SaveLot(input, "kornfeld", 0, 1m), wanted));
            sim = Simulation.Load(rules, JsonSerializer.Serialize(state));
            foreach (var r in rules.Routes.Where(r => r.A == city || r.B == city)) sim.Market.SetRoadState(r.A, r.B, "blocked");
            if (!sim.Trade(input, false, wanted, allowLoss: true).Allowed || sim.Market.SellStock(city, input) != wanted)
                throw new Exception($"{city}/{input} sales must refill workshop stock");
            sim.Market.AdvanceDay();
            if (sim.Market.LastProduction(city, output) != Math.Min(capacity, wanted) || sim.Market.SellStock(city, input) != 0)
                throw new Exception($"{city}/{output} must restart at the exact available input and consume it");
        }
        Console.WriteLine("PASS 34 Workshop: all seven recipes consume the exact input, stop without it and restart on delivery.");
    }

    public static void RejectObsoleteSave(Balance rules)
    {
        var fresh = new Simulation(rules, "kornfeld", 271);
        var state = JsonSerializer.Deserialize<SaveData>(fresh.Save())!;
        // Check even a version-2 save from an unchanged city: its stock and cargo belong to the old economy.
        var legacy = JsonSerializer.Serialize(state with { Version = 2, Cash = 1m, Day = 270 });
        try
        {
            Simulation.Load(rules, legacy);
            throw new Exception("The expansion must reject version 2, even from a city that kept its ID");
        }
        catch (InvalidDataException e) when (e.Message.Contains("save version 2", StringComparison.Ordinal)) { }
        if (Simulation.Load(rules, fresh.Save()).Save() != fresh.Save())
            throw new Exception("The new save version must round-trip exactly");
        Console.WriteLine("PASS 38 Expansion save: reject v2 before applying old world state; current saves round-trip.");
    }
}
