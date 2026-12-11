using System.Text.Json;
using Muyeok.Core;

internal static class AutoRouteFixTest
{
    private static void Check(bool ok, string text)
    {
        if (!ok) throw new Exception(text);
    }

    private static AutoStop Stop(Simulation sim, string city, params string[] goods) => new(city,
        sim.Rules.Goods.Keys.ToDictionary(g => g, g => goods.Contains(g) ? "normal" : "forbid"), new());

    public static void FoodReserve(Balance rules)
    {
        foreach (var mode in new[] { "auto", "profit" })
        foreach (var next in new[] { "tiel", "eisenburg" })
        {
            const string here = "salzbrueck";
            var sim = AutoRouteTest.Party(rules, 20, origin: here);
            var path = sim.FindRoute(next)!;
            var days = path.TotalKm / (rules.Travel.BaseKmPerDay * sim.SpeedForEstimate);
            var keep = (int)Math.Ceiling(sim.FoodPerMonth * (days * (next == "tiel" ? 1 : 2) + RivalCompany.ProvisionPaddingDays) /
                rules.Time.GameDaysPerMonth);
            // Two fresh food types must share the reserve; expired food is not counted.
            var save = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
            save.Memory[next] = new MarketMemory(0, new Dictionary<string, double> { ["grain"] = 0.01, ["sausage"] = 0.01 });
            save.Cargo.Add(new SaveLot("sausage", "tiel", -rules.Goods["sausage"].ShelfLifeDays!.Value, 1m));
            save.Cargo.AddRange(Enumerable.Repeat(new SaveLot("grain", "tiel", 0, 1m), keep / 2));
            save.Cargo.AddRange(Enumerable.Repeat(new SaveLot("sausage", "tiel", 0, 1m), keep - keep / 2 + 3));
            sim = Simulation.Load(sim.Rules, JsonSerializer.Serialize(save));
            var foodGroup = rules.Population.GroupOf("grain")!;
            Check(!rules.Goods.Keys.Any(g => rules.FoodRule.Classes.Contains(rules.Goods[g].Class) && sim.Market.CanBuy(here, g)) &&
                sim.Market.NeedShortage(here, foodGroup) > keep + 3, "Food reserve fixture must allow sale of all the food");
            Check(sim.ConfigureAutoTrade(mode, [Stop(sim, here), Stop(sim, here), Stop(sim, next)]) && sim.StartAutoTrade(),
                $"Could not start {mode} from a non-food stop");
            Check(sim.FoodCarried == keep && sim.Destination == next,
                $"{mode} to {next} must keep {keep} food, selling just the surplus; kept {sim.FoodCarried}");
            sim.CatchUp(days + 0.01);
            Check(sim.CityId == next && sim.HungerDebt == 0 &&
                sim.DrainEvents().All(e => e.Kind is not ("hungry" or "forced_food" or "inn_food")),
                $"{mode} must arrive in {next} without hunger or forced food");
        }
        Console.WriteLine("PASS 30 Food reserve: both modes sell only surplus, hold one/two legs across repeated stops, and arrive without hunger or forced food.");
    }

    public static void SellHere(Balance rules)
    {
        const string here = "salzbrueck", next = "tiel";
        foreach (var allow in new[] { false, true })
        {
            var sim = AutoRouteTest.Party(rules, 20, origin: here);
            var save = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
            var price = sim.Market.SellPriceAt(here, "beer", sim.Market.SellStock(here, "beer") + 1);
            save.Memory[next] = new MarketMemory(0, new Dictionary<string, double> { ["beer"] = price * 2 });
            save.Cargo.Add(new SaveLot("beer", "kornfeld", 0, (decimal)(price * 0.5)));
            var lossLot = new SaveLot("beer", "kornfeld", 0, (decimal)(price * 1.5));
            save.Cargo.Add(lossLot);
            sim = Simulation.Load(sim.Rules, JsonSerializer.Serialize(save));
            Check(sim.SetPolicy("loss", allow ? "allow" : "avoid") &&
                sim.ConfigureAutoTrade("profit", [Stop(sim, here), Stop(sim, next)]) && sim.StartAutoTrade(), "Profit sale fixture did not start");
            var left = JsonSerializer.Deserialize<SaveData>(sim.Save())!.Cargo;
            Check(allow ? left.Count == 0 : left.SequenceEqual([lossLot]),
                "Profit must sell the profitable lot despite the higher price elsewhere, and keep the loss lot only when avoiding loss");
        }
        Console.WriteLine("PASS 31 Profit sale: no higher-price hold, but loss avoidance still protects a loss-making lot.");
    }
}
