using Muyeok.Core;
using System.Text.Json.Nodes;

static partial class WarChecks
{
    static void MixedPrecision(Balance live, string file)
    {
        var b = Fixed(live) with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 90 } };
        Market Mixed()
        {
            // (125/100) * (1250/100) * (640/100) = 100: 100 * (3 + log10(100)) = 500.
            var m = new Market(b, 7);
            m.SetPopulation("lamarche", 125);
            m.SetPopulation("montroche", 1250);
            m.SetPopulation("beaumarche", 640);
            m.DeliverFood("tiel", 1_000_000);
            return m;
        }
        var m = Mixed();
        m.DeliverFood("lamarche", 31499);
        Check(!m.RallyRumor(West), "mixed: one below 70%");
        m.DeliverFood("lamarche", 1);
        bool hint = m.RallyRumor(West);
        m.DeliverFood("lamarche", 13499);
        m.AdvanceDay();
        Check(m.ExportWars() is null, "mixed: one below 100%");
        m.DeliverFood("lamarche", 1);
        m.AdvanceDay();
        bool exact = m.ExportWars() is [{ A: West, B: Empire }];
        bool Wins(int west, int south, string expected)
        {
            var pair = Mixed();
            pair.DeliverFood("lamarche", west);
            pair.DeliverFood("tamast", south);
            pair.AdvanceDay();
            return pair.ExportWars() is [{ A: var first, B: Empire }] && first == expected;
        }
        bool tied = Wins(50000, 20000, West);
        Check(Wins(50001, 20000, West) && Wins(50000, 20001, South), "mixed: real one-unit leads");

        // Exercise the actual JSON loader. The isolated test assembly owns its bin/ fixtures.
        var doc = JsonNode.Parse(File.ReadAllText(file))!;
        bool Accepted(string number)
        {
            var input = Path.Combine(AppContext.BaseDirectory, $"war-precision-{number}.json");
            doc["war_cycle"]!["gauge_threshold_days"] = JsonNode.Parse(number);
            File.WriteAllText(input, doc.ToJsonString());
            try { Balance.Load(input); return true; }
            catch (InvalidDataException) { return false; }
        }
        var bad = new[] { "1.100000000000001", "1.10000000000000000000001", "1100000000000001e-15" };
        var accepted = bad.Where(Accepted).ToArray();
        Check(Accepted("1.1000000000000000") && Accepted("11e-1") && Accepted("1.23456789012345"),
            "valid precision, trailing zeros, exponent");
        Check(hint && exact && tied && accepted.Length == 0,
            $"mixed: hint={hint}, exact={exact}, tie={tied}, invalid T accepted={string.Join(',', accepted)}");
        Console.WriteLine("PASS mixed log sum, exact 70%/100%, tie and one-unit leads, raw T precision");
    }
}
