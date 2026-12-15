using System.Text.Json;
using Muyeok.Core;

static partial class WorkshopChecks
{
    static SaveData State(Simulation s) => JsonSerializer.Deserialize<SaveData>(s.Save())!;
    static Simulation WithGoods(Simulation s, string good, int n, string from = "waldheim")
    {
        var save = State(s);
        for (var i = 0; i < n; i++) save.Cargo.Add(new(good, from, s.Day, 1m));
        return Simulation.Load(s.Rules, JsonSerializer.Serialize(save));
    }

    static void Delivery(Balance b)
    {
        var s = WithGoods(new Simulation(b, "tiel"), "glass", 2);
        var market = s.Market;
        var glass = market.WorkshopDemand("tiel", "glass");
        var iron = market.WorkshopDemand("tiel", "iron");
        var before = s.Save();
        Require(s.Quote("glass", false, 1).Units == 1 && !s.Trade("iron", false, 1).Allowed && s.Save() == before,
            "quote or failed trade mutated state");
        Require(s.Trade("glass", false, 1).Units == 1, "sell one glass");
        s.AdvanceDay();
        Near(market.LastProduction("tiel", "craft"), 1, "actual delivery is consumed");
        Near(market.SellStock("tiel", "glass"), 0, "first sale must immediately stop NPC refill");
        Near(market.SellStock("tiel", "iron"), 0.6 * iron, "other input still supplied");
        Console.WriteLine("PASS verified sale suppresses only the supplied input; quote and refusal inert");
        s.CatchUp(28);
        Require(s.Day == 29, "checkpoint day");
        Near(market.SellStock("tiel", "glass"), 0, "blocked through 29");
        var copy = Simulation.Load(s.Rules, s.Save());
        s.AdvanceDay(); copy.CatchUp(1);
        Near(market.SellStock("tiel", "glass"), 0.5 * glass, "revival day 30");
        Require(s.Save() == copy.Save(), "v4 catch-up at revival");
        s.CatchUp(70);
        Near(market.LastProduction("tiel", "craft"), 0.5 * glass, "only minimum after revival");
        Require(s.Trade("glass", false, 1).Units == 1, "renewed sale");
        s.AdvanceDay();
        Near(market.SellStock("tiel", "glass"), 0, "new sale pauses revived supply");
        Console.WriteLine("PASS day 29/30, sustained minimum, v4 catch-up, new sale");
    }
}
