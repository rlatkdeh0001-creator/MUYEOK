using System.Text.Json;
using System.Text.Json.Nodes;
using Muyeok.Core;

static partial class WarChecks
{
    static void Integrity(Balance b)
    {
        var rules = b with { WarCycle = b.WarCycle! with { GaugeThresholdDays = 90, NpcGaugeShare = 0.1m } };
        var errors = new List<string>();
        void Case(string title, Action test)
        {
            try { test(); Console.WriteLine("PASS " + title); }
            catch (Exception ex) { errors.Add(title); Console.WriteLine($"FAIL {title}: {ex.Message}"); }
        }
        void Reject(string text)
        {
            try { Simulation.Load(rules, text); }
            catch (Exception ex) when (ex is InvalidDataException or JsonException) { return; }
            throw new InvalidDataException("invalid v4 accepted");
        }
        JsonNode World(string city, int day)
        {
            var sim = new Simulation(rules, "kornfeld", 7);
            sim.Market.DeliverFood(city, 1_000_000);
            sim.CatchUp(day);
            return JsonNode.Parse(sim.Save())!;
        }
        var initial = World("tamast", 0);
        initial["MarketStock"]!["N|tamast|식료품"] = 4749.999999937499;
        initial["RealmFood"]![0]!["Units"] = 17989.999999999m;
        foreach (var offline in new[] { false, true })
        Case($"rounded once at 100.00000000500012, offline={offline}", () => {
            var sim = Simulation.Load(rules, initial.ToJsonString());
            decimal gross = 0, added = 0;
            sim.Market.NpcFoodDelivered += (realm, raw, credit) => {
                if (realm == South) (gross, added) = (raw, credit);
            };
            if (offline) sim.CatchUp(1); else sim.AdvanceDay();
            Check(gross == 100.00000000500012m && added == 10.000000001m && sim.Market.RealmFood(South) == 18000 &&
                sim.Market.ExportWars() is [{ Opening: { Attacker: South, AttackerFill: 1 } }],
                $"observed {gross} / {added} / {sim.Market.RealmFood(South)} / {sim.Market.PhaseBetween(South, Empire)}");
        });
        Case("no double rounding of a high-precision share", () => {
            var precise = rules with { WarCycle = rules.WarCycle! with { NpcGaugeShare = 0.1000000000099998799994999940m } };
            var sim = Simulation.Load(precise, initial.ToJsonString());
            decimal gross = 0, added = 0;
            sim.Market.NpcFoodDelivered += (realm, raw, credit) => {
                if (realm == South) (gross, added) = (raw, credit);
            };
            sim.AdvanceDay();
            // 100.00000000500012 × share = 10.000000001499999999999999999983099909999280.
            Check(gross == 100.00000000500012m && added == 10.000000001m && sim.Market.RealmFood(South) == 18000,
                $"observed {gross} / {added} / {sim.Market.RealmFood(South)}");
        });
        string Amount(string value)
        {
            var json = initial.ToJsonString();
            var text = json.Replace("\"Units\":17989.999999999", "\"Units\":" + value);
            Check(text != json, "missing test gauge");
            return text;
        }
        foreach (var invalid in new[] { "12599.9999999999999999999999999", "9223372034707292160.0000000001" })
            Case("reject raw gauge " + invalid, () => Reject(Amount(invalid)));
        Case("accept exact gauge with exponent and redundant zeroes", () => {
            foreach (var text in new[] { "1.26000000000000000000000000000000e4", "12600000000000e-9", "12600.000000000000000" })
                Check(Simulation.Load(rules, Amount(text)).Market.RealmFood(South) == 12600, text);
        });
        var opening = World("tamast", 1);
        var first = opening["Wars"]![0]!;
        Check(first["Opening"] != null && first.AsObject().Remove("HasTensionEvents"), "missing auto marker");
        foreach (var realm in new[] { South, Empire })
        foreach (var key in new[] { "E", "ET" })
            Check(opening["MarketStock"]!.AsObject().Remove($"{key}|{realm}|tension"), "missing clock");
        Case("automatic tension cannot lose marker and both clocks", () => Reject(opening.ToJsonString()));
        var south = World("tamast", 91)["Wars"]![0]!;
        var west = World("lamarche", 91)["Wars"]![0]!;
        Check(south["Opening"] != null && west["Opening"] != null, "two wars");
        foreach (var reverse in new[] { false, true })
        {
            var world = World("tamast", 91);
            world["Wars"] = new JsonArray((reverse ? west : south).DeepClone(), (reverse ? south : west).DeepClone());
            Case($"reject two simultaneous automatic wars, reversed={reverse}", () => Reject(world.ToJsonString()));
        }
        Check(errors.Count == 0, $"integrity failures: {errors.Count}");
    }
}
