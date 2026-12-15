using Muyeok.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

static partial class WorkshopChecks
{
    static void Protect(Balance live)
    {
        var rules = Quiet(live) with { Rivals = live.Rivals };
        var s = WithGoods(new Simulation(rules, "tiel"), "glass", 1);
        Require(s.Trade("glass", false, 1).Allowed, "protection setup");
        var save = State(s);
        var first = Single(s);
        void Reject(SaveData bad, string label) => RejectText(JsonSerializer.Serialize(bad), label);
        void RejectText(string text, string label)
        {
            try { Simulation.Load(rules, text); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException) { return; }
            throw new InvalidDataException($"accepted malformed workshop save: {label}");
        }
        Reject(save with { WorkshopSupply = [first, first] }, "duplicate");
        Reject(save with { WorkshopSupply = [first with { Good = "fish" }] }, "non-input");
        Reject(save with { WorkshopSupply = [first with { LastDay = 1 }] }, "future");
        Reject(save with { WorkshopSupply = [first with { Recent = [new(0, 0)] }] }, "no sale");
        Reject(save with { WorkshopSupply = [first with { Recent = [new(0, 1), new(0, 1)] }] }, "duplicate day");
        Reject(save with { WorkshopSupply = [first with { Recent = [] }] }, "missing day");
        var rival = save.Rivals!.Single();
        Reject(save with { Rivals = [rival with { State = rival.State with { WorkshopSupply = [first] } }] }, "non-owner");
        foreach (var key in new[] { "LastDay", "Fulfilled", "Day" })
        {
            var root = JsonNode.Parse(s.Save())!;
            var row = root["WorkshopSupply"]![0]!;
            Require((key == "Day" ? row["Recent"]![0]! : row).AsObject().Remove(key), "missing field in fixture");
            RejectText(root.ToJsonString(), key);
        }
        Require(Simulation.Load(rules, s.Save()).Save() == s.Save(), "owner-only normal roundtrip");
        Console.WriteLine("PASS reject wrong owner, duplicate, unknown input, future, corrupt or missing deliveries");
    }

    static void AutoDelivery(Balance live)
    {
        var b = Quiet(live) with { Player = live.Player with { StartingCash = 10000,
            StartParty = new(Enumerable.Repeat("normal", 18).ToArray(), 0) },
            PriceModel = live.PriceModel with { Events = null, Noise = null },
            Encounters = live.Encounters with { ChancePerDay = new() } };
        var s = new Simulation(b, "mittelfeld", 2026);
        AutoStop load = new("mittelfeld", new(), new());
        AutoStop unload = new("tiel", new(), new());
        load.Orders["woad"] = new(10, 0);
        unload.Orders["woad"] = new(0, -1);
        Require(s.ConfigureAutoTrade("manual", [load, unload]) && s.StartAutoTrade(), "manual route");
        var from = s.Save();
        var copy = Simulation.Load(b, from);
        s.AdvanceTime(12); copy.CatchUp(12);
        Require(s.Day == 12 && s.Save() == copy.Save(), "order route replay");
        Require(Single(s) is { City: "tiel", Good: "woad", Recent: [{ Units: 10 }] }, "actual auto supply");
        Near(s.Market.SellStock("tiel", "woad"), 0, "no NPC during auto delivery");
        var crossing = Simulation.Load(b, s.Save());
        s.AdvanceTime(60); crossing.CatchUp(60);
        Require(s.Day == 72 && s.Save() == crossing.Save() && Single(s).LastDay > 42 && s.AutoLaps > 1,
            "auto-repeat and save with active supply");
        Console.WriteLine("PASS real manual-order route keeps supplying across live/offline v4 replay");
    }
}
