using System.Text.Json;
using Muyeok.Core;

static partial class WarChecks
{
    // Controlled opportunities, not idle measurements. Only the recent price report differs
    // between each pair. No direct trade, destination override or change to rivalry or customs.
    static void ForeignFood(Balance live)
    {
        Verify("wiesental", "lamarche", West, "weidenfeld", 7, 7);
        Verify("mittelfeld", "tamast", South, "lerchenfeld", 2026, 6);

        void Verify(string from, string to, string realm, string domestic, ulong seed, int expected)
        {
            const string grain = "grain";
            var rules = live with { Rivals = [live.Rivals.Single() with { StartCity = from }] };
            var setup = new Simulation(rules, "tiel", seed);
            var m = setup.Market;
            var stock = m.ExportStock();
            // Source has surplus grain only; the remote household market is depleted.
            foreach (var good in m.Available(from))
                stock[$"P|{from}|{good}"] = good == grain ? 10 * m.NormalStock(from, grain) : 0;
            stock[$"N|{to}|식료품"] = 0;
            m.ImportStock(stock);
            var state = JsonSerializer.Deserialize<SaveData>(setup.Save())!;
            var control = Simulation.Load(rules, JsonSerializer.Serialize(state)).Rivals.Single();
            Check(!control.Sim.LastSeen.ContainsKey(to), $"unseen {to}");
            control.Act();
            Check(control.Sim.Destination == domestic, $"without news {from} should choose {domestic}");

            state.Rivals!.Single().State.Memory[to] = new(0, new Dictionary<string, double> { [grain] = m.SellPrice(to, grain) });
            var world = Simulation.Load(rules, JsonSerializer.Serialize(state));
            var rival = world.Rivals.Single();
            var sim = rival.Sim;
            Check(sim.IsForeign(to) && rules.Cities[to].Realm == realm && rules.ForeignTrade.Tariff == 0.3m &&
                  sim.CargoCount == 0 && world.Market.RealmFood(realm) == 0, $"foreign fixture {to}");
            var maxCost = (decimal)m.BuyPriceAt(from, grain, m.BuyStock(from, grain) - sim.Capacity);
            List<(string City, int Units, bool Credited)> deliveries = [];
            sim.FoodDelivered += (city, n, added) => deliveries.Add((city, n, added));
            decimal receipts = 0;
            sim.CashBook += (kind, city, good, units, amount) => {
                if (kind != "sell" || city != to || good != grain) return;
                var market = world.Market;
                var before = market.SellStock(to, grain) - units;
                var net = Enumerable.Range(1, units).Sum(i => (decimal)market.SellPriceAt(to, grain, before + i) * 0.7m);
                Check(amount == net && amount > units * maxCost, $"profitable after 30% customs at {to}");
                receipts += amount;
            };
            rival.Act();
            Check(sim.Destination == to && sim.Quantity(grain) == sim.Capacity, $"expected grain plan {from} -> {to}");
            for (var i = 0; i < 60 && sim.CityId != to; i++) world.AdvanceDay();
            Check(sim.CityId == to && receipts > 0 && deliveries.SequenceEqual([(to, expected, true)]) &&
                  world.Market.RealmFood(realm) == expected && world.Market.FoodGauge(to) == expected,
                  $"automatic sale and exact credit at {to}");
            Console.WriteLine($"PASS {from} -> {to} D{sim.Day}, grain {expected}, net receipts {receipts:F3}, control -> {domestic}");
        }
    }
}
