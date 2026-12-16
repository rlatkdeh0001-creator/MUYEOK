using System.Text.Json.Nodes;
using Muyeok.Core;

static partial class WarChecks
{
    static void Npc(Balance b, string file)
    {
        var m = new Market(b);
        Check(m.ExportRealmFood() == null, "warmup excluded");
        var stock = m.ExportStock();
        var key = "N|tamast|식료품";
        stock[key] = m.DailyNeed("tamast", "식료품") * b.PriceModel.TargetDays - 12.5;
        stock["RD|" + key] = 1;
        stock["R|" + key] = 1.5;
        m.ImportStock(stock);
        m.AdvanceDay();
        var node = JsonNode.Parse(File.ReadAllText(file))!["war_cycle"]!;
        var share = (decimal)node["npc_gauge_share"]!;
        // Exact 3/2 × share in billionths. A decimal multiply by 1.5 can round a
        // 28-place share to a false midpoint before the final rounding.
        const decimal denominator = 2e19m;
        var numerator = (share * 1e28m) * 3;
        var remainder = numerator % denominator;
        var ticks = (numerator - remainder) / denominator;
        if (remainder > denominator / 2 || remainder == denominator / 2 && ticks % 2 != 0) ticks++;
        var expected = ticks / 1e9m;
        Check(m.RealmFood(South) == expected && m.FoodGauge("tamast") == 0,
            "NPC recovery-weighted positive household flow, no town credit");
        Check(m.DeliverFood("tamast", 1) && m.RealmFood(South) == expected + 1m &&
            m.FoodGauge("tamast") == 1, "merchant still one for one");
        Console.WriteLine("PASS household import including recovery, no warmup or town credit, merchant 1x");

        var pair = new Market(b with { WarCycle = b.WarCycle! with { NpcGaugeShare = 0.100000001m } });
        stock = pair.ExportStock();
        foreach (var city in b.Cities.Keys)
            stock[$"N|{city}|식료품"] = b.PriceModel.TargetDays * pair.DailyNeed(city, "식료품");
        foreach (var city in new[] { "lamarche", "montroche" })
        {
            var household = $"N|{city}|식료품";
            stock[household] -= 12.5;
            stock["RD|" + household] = 1;
            stock["R|" + household] = 1.5;
        }
        pair.ImportStock(stock);
        pair.AdvanceDay();
        // (1.5 + 1.5) × share; rounding each city first would give 0.300000004.
        Check(pair.RealmFood(West) == 0.300000003m, "round once per realm per day, not per city");
        Console.WriteLine("PASS two NPC imports rounded once on the daily realm total");
    }
}
