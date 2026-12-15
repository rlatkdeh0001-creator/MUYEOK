using System.Text.Json;
using Muyeok.Core;

static partial class WorkshopChecks
{
    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static void Near(double actual, double expected, string name) =>
        Require(Math.Abs(actual - expected) <= 1e-9 * Math.Max(1, Math.Abs(expected)),
            $"{name}: expected {expected:R}, got {actual:R}");

    static Balance Quiet(Balance b) => b with {
        Rivals = [], RivalMeet = null, Player = b.Player with { StartingCash = 1_000_000m },
        Population = b.Population with { Growth = null },
        PriceModel = b.PriceModel with { Noise = null, Events = null, WarmupDays = 0 },
        Supply = b.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 }
    };

    static void Quarter(Balance b)
    {
        var m = new Market(b);
        var demand = m.WorkshopDemand("tiel", "glass");
        Require(demand > 0 && m.SellStock("tiel", "glass") == 0, "empty workshop");
        Near(m.FlowRate("tiel"), 0.08, "ordinary flow");
        m.AdvanceDay();
        Near(m.SellStock("tiel", "glass"), 0.6 * demand, "empty warehouse: one quarter of NPC imports");
        m.AdvanceDay();
        Near(m.LastProduction("tiel", "craft"), 0.6 * demand, "limited by delivered glass");
        Console.WriteLine("PASS quarter workshop flow; next production consumes the delivery");
    }

    static int Main(string[] args)
    {
        try
        {
            var live = Balance.Load(args.Single());
            Quarter(Quiet(live));
            Delivery(Quiet(live));
            History(Quiet(live));
            Actors(live);
            Controls(Quiet(live));
            Modifiers(Quiet(live));
            AutoDelivery(live);
            Protect(live);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine($"FAIL workshop: {e}"); return 1; }
    }
}
