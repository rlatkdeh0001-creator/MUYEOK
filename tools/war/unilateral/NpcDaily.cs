using System.Text.Json.Nodes;
using Muyeok.Core;

static partial class WarChecks
{
    static void NpcDaily(Balance b)
    {
        var rules = b with { WarCycle = b.WarCycle! with { GaugeThresholdDays = 90, NpcGaugeShare = 0.1m } };
        var sim = new Simulation(rules, "kornfeld", 7);
        sim.Market.RestoreRealmFood([new(West, 44989.999999999m)]);
        var saved = JsonNode.Parse(sim.Save())!;
        var stock = saved["MarketStock"]!.AsObject();
        string[] keys = ["N|lamarche|식료품", "N|montroche|식료품", "N|beaumarche|식료품"];
        foreach (var key in keys)
        {
            stock["RD|" + key] = 1;
            stock["R|" + key] = 0.5497558138880687;
        }
        // R: 100.00000000499992 + 4.0000000000005E-14 + 4.0000000000005E-14.
        // The first two alone exceed decimal's coefficient width; the final sum fits.
        var failures = new List<string>();
        foreach (int offset in new[] { 0, 1, 2 })
        {
            foreach (var key in keys) stock.Remove(key);
            for (int i = 0; i < keys.Length; i++)
            {
                var key = keys[(i + offset) % keys.Length];
                stock[key] = key == keys[0] ? 726.2632454542786 : 5999.999999999999;
            }
            foreach (var offline in new[] { false, true })
            {
                var world = Simulation.Load(rules, saved.ToJsonString());
                var market = world.Market;
                var order = market.ExportStock().Keys.Where(keys.Contains);
                Check(order.SequenceEqual(keys.Skip(offset).Concat(keys.Take(offset))), "household order");
                decimal total = 0, credited = 0;
                market.NpcFoodDelivered += (realm, raw, plus) => {
                    if (realm == West) (total, credited) = (raw, plus);
                };
                if (offline) world.CatchUp(1); else world.AdvanceDay();
                var phase = market.WarBetween(West, Empire);
                var diagnostic = $"order={offset} offline={offline}: {total} / {credited} / {market.RealmFood(West)} / {market.PhaseBetween(West, Empire)}";
                if (total != 100.00000000500000000000000001m || credited != 10.000000001m ||
                    market.RealmFood(West) != 45000 || phase is not { Phase: WarPhase.Tension, DaysLeft: 90,
                        Opening: { Attacker: West, AttackerFill: 1 } }) failures.Add(diagnostic);
                else Console.WriteLine("PASS exact national daily sum " + diagnostic);
            }
        }
        // A positive import below decimal's smallest scale still breaks a midpoint tie.
        stock[keys[0]] = 1750;
        stock[keys[2]] = 6000;
        stock["R|" + keys[0]] = 1.00000000005;
        stock["R|" + keys[1]] = 5.497558138880687e-17;
        var wide = Simulation.Load(rules, saved.ToJsonString());
        wide.AdvanceDay();
        if (wide.Market.RealmFood(West) != 45000 || wide.Market.PhaseBetween(West, Empire) != WarPhase.Tension)
            failures.Add($"sub-decimal import lost: {wide.Market.RealmFood(West)}");
        else Console.WriteLine("PASS sub-decimal import breaks a daily midpoint tie");
        Check(failures.Count == 0, "daily flow depends on city order: " + string.Join("; ", failures));
    }
}
