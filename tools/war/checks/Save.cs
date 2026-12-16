using Muyeok.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

static partial class WarChecks
{
    static void Storage(Balance live, Balance b)
    {
        var legacy = new Simulation(live, "tamast", 7);
        legacy.Market.DeliverFood("tamast", 10_000_000);
        legacy.Market.DeliverFood("tiel", 10_000_000);
        legacy.AdvanceDay();
        var old = legacy.Save();
        Check(legacy.Market.ExportWars() == null && legacy.Market.RealmFood(South) == 0 &&
            !old.Contains("\"RealmFood\"") && !legacy.RumorPool().Any(r => r.Kind == "rally"), "auto false inert");
        var s = Simulation.Load(b, old);
        Check(s.Market.RealmFood(South) == 0 && s.Market.FoodGauge("tamast") == 10_000_000 &&
            s.Save() == old, "no backfill from legacy town gauges");
        Console.WriteLine("PASS auto false and old v4: no war, no historical realm credit or new save fields");
        s.Market.DeliverFood("tamast", 10_000_000);
        Check(s.HearRumors().Rumors is [{ Kind: "rally", Place: South }], "heard rally");
        var text = s.Save();
        var loaded = Simulation.Load(b, text);
        Check(loaded.Market.RealmFood(South) == 10_000_000 && loaded.Market.RallyRumor(South) &&
            loaded.Save() == text && text.Split("\"RealmFood\":").Length == 2 &&
            !loaded.HearRumors().Rumors.Any(r => r.Kind == "rally"), "restore realm food and already heard rumour exactly once");
        Console.WriteLine("PASS shared gauge and paid rally topic survive save without duplicate drink");

        static void Reject(Balance rules, string json, string label, Action<JsonObject> mutate)
        {
            var node = JsonNode.Parse(json)!.AsObject();
            mutate(node);
            try { Simulation.Load(rules, node.ToJsonString()); }
            catch (Exception e) when (e is JsonException or InvalidDataException) { return; }
            throw new InvalidOperationException("accepted bad save: " + label);
        }
        Reject(b, text, "duplicate", j => j["RealmFood"]!.AsArray().Add(j["RealmFood"]![0]!.DeepClone()));
        Reject(b, text, "negative", j => j["RealmFood"]![0]!["Units"] = -1);
        Reject(b, text, "overflow next sale", j => j["RealmFood"]![0]!["Units"] = long.MaxValue);
        Reject(b, text, "empty", j => j["RealmFood"] = new JsonArray());
        Reject(b, text, "missing", j => j["RealmFood"]![0]!.AsObject().Remove("Units"));
        Reject(b, text, "null record", j => j["RealmFood"]![0] = null);
        Reject(b, text, "unknown", j => j["RealmFood"]![0]!["Realm"] = "north_duchy");
        Reject(b, text, "owner", j => j["Rivals"]![0]!["State"]!["RealmFood"] = j["RealmFood"]!.DeepClone());
        Console.WriteLine("PASS reject duplicate, negative, missing, null, cityless and rival-owned realm food");

        s = new Simulation(b with { Player = b.Player with { StartingCash = 1_000_000m } }, "kornfeld", 42);
        s.Market.DeliverFood("tamast", 10_000_000);
        s.Market.DeliverFood("tiel", 10_000_000);
        foreach (var day in new[] { 1, 30, 60, 90, 91, 450, 451, 510, 511 })
        {
            s.CatchUp(day - s.Day);
            Check(s.Day == day && !s.Bankrupt, "replay reached day");
            if (day <= 90) Check(s.HearRumors().Rumors is [{ Kind: "tension" }], "paid tension story");
            text = s.Save();
            loaded = Simulation.Load(s.Rules, text);
            Check(loaded.Save() == text && loaded.RumorPool().SequenceEqual(s.RumorPool()), $"immediate v4 day {day}");
            if (day == 30)
            {
                Check(!Simulation.Load(s.Rules, text).HearRumors().Rumors.Any(r => r.Kind == "tension"), "no repeated tension");
                Reject(s.Rules, text, "wrong stage", j => j["MarketStock"]!["E|morkia|tension"] = 1);
                Reject(s.Rules, text, "missing opposing event", j => {
                    j["MarketStock"]!.AsObject().Remove("E|morkia|tension");
                    j["MarketStock"]!.AsObject().Remove("ET|morkia|tension");
                });
            }
            loaded.AdvanceDay();
            s.CatchUp(1);
            Check(loaded.Day == day + 1 && loaded.Save() == s.Save(), $"live vs offline next tick day {day}");
        }
        Console.WriteLine("PASS W2 event, heard pair, stage and v4 live/offline on both sides of each phase boundary");
    }
}
