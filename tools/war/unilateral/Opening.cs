using System.Text.Json;
using System.Text.Json.Nodes;
using Muyeok.Core;

static partial class WarChecks
{
    static void Opening(Balance rules)
    {
        var sim = new Simulation(rules, "tiel", 7);
        var m = sim.Market;
        m.DeliverFood("tiel", 4625);
        m.DeliverFood("lamarche", 125);
        m.DeliverFood("tamast", 80);
        sim.AdvanceDay();
        var save = sim.Save();
        var note = JsonNode.Parse(save)!["Wars"]![0]!["Opening"];
        Check(note != null && (string?)note["Attacker"] == Empire && (string?)note["Defender"] == West &&
            (double?)note["AttackerFill"] == 1.25 && (double?)note["DefenderFill"] == 0.25 &&
            (string?)note["Kind"] == "attack", "oriented snapshot, not sorted pair or capped fill");
        foreach (var edit in new Action<JsonNode>[] {
            n => n["Attacker"] = West, n => n["Defender"] = South,
            n => n["AttackerFill"] = 0.99, n => n["DefenderFill"] = -1,
            n => n["Kind"] = "reconquest", n => n.AsObject().Remove("DefenderFill") })
        {
            var bad = JsonNode.Parse(save)!;
            edit(bad["Wars"]![0]!["Opening"]!);
            try { Simulation.Load(rules, bad.ToJsonString()); }
            catch (Exception e) when (e is InvalidDataException or JsonException) { continue; }
            throw new InvalidDataException("accepted broken opening");
        }
        // A later population change must never rewrite the historical ratio.
        m.SetPopulation("lamarche", 1000);
        foreach (var d in new[] { 1, 90, 91, 450, 451, 510 })
        {
            sim.CatchUp(d - sim.Day);
            var text = sim.Save();
            var loaded = Simulation.Load(rules, text);
            Check(sim.Day == d && loaded.Save() == text &&
                JsonNode.DeepEquals(note, JsonNode.Parse(text)!["Wars"]![0]!["Opening"]), "frozen opening D" + d);
            if (d <= 450) Check(m.RealmFood(Empire) == 4625 && m.RealmFood(West) == 125, "frozen gauges");
            else Check(m.RealmFood(Empire) == 0 && m.RealmFood(West) == 0, "postwar cleared");
            Check(!m.DeliverFood("tiel", 1) && !m.DeliverFood("lamarche", 1), "no merchant credit while busy");
        }
        Check(m.FoodGauge("tiel") == 4631 && m.FoodGauge("lamarche") == 131, "town gauges still get merchant sales");
        Console.WriteLine("PASS attack direction, uncapped frozen fills, invalid records, war-end reset, v4 at boundaries");
    }
}
