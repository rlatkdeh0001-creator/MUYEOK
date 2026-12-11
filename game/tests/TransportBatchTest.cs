using Muyeok.Core;

internal static class TransportBatchTest
{
    public static void Run(Balance rules)
    {
        var sim = new Simulation(rules with { Rivals = Array.Empty<RivalRules>() }, "kornfeld", 2801);
        var price = rules.Transport.Breeds["normal"].Price!.Value;
        var original = sim.Horses.Count(h => h == "normal");
        var stock = sim.Stables.Stock("kornfeld", "normal");
        sim.DebugSetCash(4 * price);
        var target = sim.PurchaseBatch("horse", "normal", original + 2, matchTarget: true);
        Check(target.Bought == 2 && sim.Cash == 2 * price && sim.Horses.Count(h => h == "normal") == original + 2,
            "Matching a breed's target must buy exactly the shortfall");
        var alreadyMet = sim.PurchaseBatch("horse", "normal", original, matchTarget: true);
        Check(alreadyMet.Bought == 0 && sim.Cash == 2 * price, "A lower target must not sell horses");
        var limited = sim.PurchaseBatch("horse", "normal", 3, matchTarget: false);
        Check(limited.Bought == 2 && limited.Failure == PurchaseFailure.NoCash && sim.Cash == 0 &&
            sim.Stables.Stock("kornfeld", "normal") == stock - 4, "Cash-limited batch must commit only affordable animals");
        sim.DebugSetCash(rules.Transport.Wagon.Price * 3);
        var canPull = Math.Min(3, sim.Horses.Count / rules.Transport.Wagon.HorsesPerWagon);
        var wagons = sim.PurchaseBatch("wagon", "wagon", 3, matchTarget: true);
        Check(wagons.Bought == canPull && sim.Wagons == canPull, "Wagon target must keep the original pulling requirement");
        Check(sim.PurchaseBatch("horse", "fantasy", 1, matchTarget: false).Failure == PurchaseFailure.NoFacility,
            "Fantastical horses must not enter the purchase catalog");
        Console.WriteLine("PASS 28 Transport batches: exact target, no sales, partial cash-limited purchase, unchanged wagon requirements.");
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
