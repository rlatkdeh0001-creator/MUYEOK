using System.Text.Json;
using System.Text.Json.Nodes;
using Muyeok.Core;

static partial class WarChecks
{
    static void Settings(string file, WarCycleRules rules)
    {
        var original = JsonNode.Parse(File.ReadAllText(file))!;
        var cycle = original["war_cycle"]!;
        Check((decimal?)cycle["empire_offense_debuff"] == 0.5m && (decimal?)cycle["npc_gauge_share"] is > 0 and <= 1,
            "live settings absent");
        Check(rules.NpcGaugeShare == (decimal?)cycle["npc_gauge_share"] && rules.EmpireOffenseDebuff == 0.5m, "parsed settings");
        var keys = new[] { "npc_gauge_share", "empire_offense_debuff" };
        foreach (var key in keys)
        foreach (var bad in new string?[] { null, "null", "-0.01", "1.01", "1e-50", "1.000000000000000000000000000001" })
        {
            var copy = original.DeepClone();
            if (bad == null) copy["war_cycle"]!.AsObject().Remove(key);
            else copy["war_cycle"]![key] = JsonNode.Parse(bad);
            var path = Path.Combine(AppContext.BaseDirectory, "war-config.json");
            File.WriteAllText(path, copy.ToJsonString());
            try { Balance.Load(path); }
            catch (Exception e) when (e is InvalidDataException or JsonException) { continue; }
            throw new InvalidDataException($"invalid {key} accepted: {bad ?? "missing"}");
        }
        Console.WriteLine("PASS live settings, missing/negative/out-of-range/precision rejection");
    }
}
