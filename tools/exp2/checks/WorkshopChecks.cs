using Muyeok.Core;

internal static class WorkshopChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    private static Simulation Isolate(Balance live, string city, params string[] outputs)
    {
        var town = live.Cities[city];
        var isolated = live with {
            PriceModel = live.PriceModel with { WarmupDays = 0, Events = null, Noise = null },
            Rivals = [], Population = live.Population with { Growth = null },
            Cities = new(live.Cities) { [city] = town with { Prod = outputs.ToDictionary(k => k, k => town.Prod[k]) } }
        };
        var sim = new Simulation(isolated, city, 2529);
        BlockDeliveries(sim, city);
        return sim;
    }

    // SetRoadState is a test override, not part of the save.
    private static void BlockDeliveries(Simulation sim, string city)
    {
        foreach (var road in sim.Rules.Routes.Where(r => r.A == city || r.B == city))
            sim.Market.SetRoadState(road.A, road.B, "blocked");
        Check(sim.Market.FlowRate(city) == 0, $"NPC supply still enabled: {city}");
    }

    private static readonly (string City, string Product, string A, string B)[] Pairs = [
        ("tiel", "arquebus", "iron", "powder"), ("tiel", "dyed_cloth", "cloth", "woad"),
        ("marktdorf", "sweets", "honey", "spice")
    ];

    public static void Paired(Balance live)
    {
        foreach (var (city, output, a, b) in Pairs)
        {
            Check(live.Cities.Where(p => p.Value.Prod.ContainsKey(output)).Select(p => p.Key).SequenceEqual([city]),
                $"Missing or misplaced {city}/{output}");
            foreach (var (first, second) in new[] { (a, b), (b, a) })
            {
                var sim = Isolate(live, city, output);
                var market = sim.Market;
                var capacity = market.DailyProduction(city, output);
                Check(capacity >= 3 && market.WorkshopDemand(city, first) == capacity && market.WorkshopDemand(city, second) == capacity,
                    $"Both inputs must be requested 1:1 for {city}/{output}");
                market.AdvanceDay();
                Check(market.LastProduction(city, output) == 0, $"Free {output}");
                Check(market.AddStock(city, first, 3) == 0, $"Input missed workshop: {first}");
                market.AdvanceDay();
                Check(market.LastProduction(city, output) == 0 && market.SellStock(city, first) == 3,
                    $"Without {second} the {first} stock must remain untouched");
                var save = sim.Save();
                var copy = Simulation.Load(sim.Rules, save);
                Check(copy.Save() == save, $"One input save {first}");
                BlockDeliveries(copy, city);
                foreach (var m in new[] { market, copy.Market })
                {
                    m.AddStock(city, second, 2);
                    m.AdvanceDay();
                    Check(m.LastProduction(city, output) == 2 && m.SellStock(city, first) == 1 && m.SellStock(city, second) == 0,
                        $"Limit by {second}, 3:2 -> 2 with one {first} left");
                    m.AdvanceDay();
                    Check(m.LastProduction(city, output) == 0 && m.SellStock(city, first) == 1, $"Repeated production: {output}");
                    m.AddStock(city, second, 1);
                    m.AdvanceDay();
                    Check(m.LastProduction(city, output) == 1 && m.SellStock(city, first) == 0 && m.SellStock(city, second) == 0,
                        $"Resupply {output}");
                }
                Check(sim.Save() == copy.Save(), $"Resume diverged: {output}");
            }
            Console.WriteLine($"PASS EXP2 pair {city}/{output}: either input missing, unequal stocks both ways, refill and v4 resume");
        }
        PairedLimits(live);
    }

    private static void PairedLimits(Balance live)
    {
        // Reverse both the recipe and input order: a dependency that is second must run first.
        const string city = "tiel", output = "dyed_cloth";
        var recipes = live.Processing.Reverse().ToDictionary();
        recipes[output] = new([new("woad", 1), new("cloth", 1)]);
        var m = Isolate(live with { Processing = recipes }, city, output, "cloth").Market;
        m.AddStock(city, "wool", 2);
        m.AddStock(city, "cloth", 4);
        m.AddStock(city, "woad", 3);
        m.AdvanceDay();
        Check(m.LastProduction(city, output) == 3 && m.LastProduction(city, "cloth") == 2 &&
            m.BuyStock(city, "cloth") == 0 && m.SellStock(city, "cloth") == 3 && m.SellStock(city, "woad") == 0,
            "Use same-day cloth first, then only one imported cloth");

        // Synthetic ratio change and two workshops sharing a warehouse, with a capacity limit.
        recipes[output] = new([new("woad", 2), new("glass", 1)]);
        m = Isolate(live with { Processing = recipes }, city, output, "craft").Market;
        var cap = m.DailyProduction(city, output);
        var amount = (int)Math.Ceiling(cap * 3);
        Check(m.WorkshopDemand(city, "glass") == cap + m.DailyProduction(city, "craft") &&
              m.WorkshopDemand(city, "woad") == 2 * cap, "Aggregate shared warehouse demand");
        m.AddStock(city, "woad", amount);
        m.AddStock(city, "glass", (int)Math.Ceiling(cap) + 1);
        m.AdvanceDay();
        Check(m.LastProduction(city, output) == cap && m.SellStock(city, "woad") == amount - 2 * cap &&
              m.LastProduction(city, "craft") == Math.Ceiling(cap) + 1 - cap && m.SellStock(city, "glass") == 0,
              "Capacity cap or double use of shared glass");

        void Reject(params Ingredient[] items)
        {
            recipes[output] = new(items);
            try { Isolate(live with { Processing = recipes }, city, output); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid recipe accepted");
        }
        Reject();
        Reject(new("woad", 1), new("woad", 1));
        Reject(new("woad", 1), new(output, 1));
        Reject(new("woad", 1), new("unknown", 1));
        Reject(new("woad", 1), new("cloth", 0));
        Reject(new("woad", 1), new("cloth", double.NaN));
        Console.WriteLine("PASS EXP2 pairs: local before imports, second dependency, capacity, shared warehouse, ratios and malformed recipes");
    }

    private static void SingleInput(Balance live)
    {
        var inputs = new Dictionary<string, string> {
            ["beer"] = "barley", ["meat"] = "livestock", ["sausage"] = "meat", ["iron"] = "iron_ore",
            ["sword"] = "iron_ore", ["cloth"] = "wool", ["craft"] = "glass", ["wood"] = "logs",
            ["furniture"] = "wood", ["lime"] = "stone", ["brick"] = "clay", ["glass"] = "silica",
            ["powder"] = "saltpeter", ["armor"] = "iron", ["silver"] = "silver_ore", ["wine"] = "grape",
            ["spirits"] = "wine"
        };
        var pairProducts = Pairs.Select(p => p.Product).ToHashSet();
        Check(live.Goods.Count == 42 && live.Goods.Keys.Except(pairProducts).Count() == 39 &&
              inputs.Keys.Concat(pairProducts).ToHashSet().SetEquals(live.Processing.Keys), "Stage 1 goods / recipes plus exactly three pairs");
        Check(live.Goods["sweets"] is { Name: "과자", Category: 2, Class: "기호품", ShelfLifeDays: 120 }, "Sweets data");
        Check(live.Cities["tiel"].Prod.Count == 5 && live.Cities["marktdorf"].Prod.Count == 4, "New slots");
        Check(live.Goods["grape"] is { Class: "식료품", ShelfLifeDays: 20 }, "Grapes must be perishable food");
        Check(new[] { "stone", "lime", "brick", "glass" }.All(g => live.Goods[g] is { Class: "공업품", Category: 2 }), "Construction class");
        Check(live.Cities.Values.All(c => c.Prod.Count > 0 && c.Prod.All(p => p.Value > 0 && live.Goods.ContainsKey(p.Key))), "Invalid city production");
        Check(live.Cities["holzhafen"].Prod.Keys.ToHashSet().SetEquals(["logs", "fish", "wood", "furniture"]), "Holzhafen slots");
        Check(live.Cities["waldheim"].Prod.ContainsKey("glass") && live.Cities["tiel"].Prod.ContainsKey("craft") &&
              live.Cities["eisenburg"].Prod.ContainsKey("armor"), "Missing workshop");
        Check(live.Cities.Where(c => c.Value.Prod.ContainsKey("logs")).Select(c => c.Key).ToHashSet()
                  .SetEquals(["holzhafen", "waldheim", "nordwald", "torburg"]), "Log producers");
        var count = 0;
        foreach (var (output, input) in inputs)
        {
            var formula = live.Processing[output];
            var units = output == "meat" ? 3 : 1;
            Check(formula.Input == input && formula.UnitsPerOutput == 1.0 / units, $"{input} -> {output} rate");
            var producers = live.Cities.Where(p => p.Value.Prod.ContainsKey(output)).Select(p => p.Key).ToArray();
            Check(producers.Length != 0, $"No producer: {output}");
            foreach (var city in producers)
            {
                var market = Isolate(live, city, output).Market;
                market.AdvanceDay();
                Check(market.IsWorkshopInput(city, input) && market.LastProduction(city, output) == 0, $"Free {output} in {city}");
                Check(market.DailyProduction(city, output) >= units, $"Insufficient test capacity {city}/{output}");
                market.AddStock(city, input, 1);
                market.AdvanceDay();
                Check(market.LastProduction(city, output) == units && market.SellStock(city, input) == 0, $"Wrong yield {city}/{output}");
                market.AdvanceDay();
                Check(market.LastProduction(city, output) == 0, $"Repeated use {city}/{output}");
                count++;
            }
        }
        Console.WriteLine($"PASS EXP2 single: {live.Goods.Count} goods, {inputs.Count} recipes, {count} workshops with/without input");
    }

    private static void Chains(Balance live)
    {
        const string port = "holzhafen", forest = "waldheim", capital = "tiel";
        // No NPC supply, no local logging. List the finished product first to exercise ordering.
        var portMarket = Isolate(live, port, "furniture", "wood").Market;
        portMarket.AdvanceDay();
        Check(portMarket.LastProduction(port, "wood") == 0 && portMarket.LastProduction(port, "furniture") == 0,
            "Furniture without logs or lumber");
        portMarket.AddStock(port, "logs", 1);
        portMarket.AdvanceDay();
        Check(portMarket.LastProduction(port, "wood") == 1 && portMarket.LastProduction(port, "furniture") == 1 &&
              portMarket.BuyStock(port, "wood") == 0 && portMarket.SellStock(port, "logs") == 0,
              "Local lumber not consumed exactly once");
        portMarket.AdvanceDay();
        Check(portMarket.LastProduction(port, "furniture") == 0, "Reused local lumber");

        // Move the actual intermediate output between two cut-off markets, not free glass at Tiel.
        var supplier = Isolate(live, forest, "glass").Market;
        var buyer = Isolate(live, capital, "craft").Market;
        supplier.AddStock(forest, "silica", 1);
        supplier.AdvanceDay();
        buyer.AddStock(capital, "wood", 1);
        buyer.AdvanceDay();
        Check(supplier.BuyStock(forest, "glass") == 1 && buyer.LastProduction(capital, "craft") == 0,
              "Silica yield or old wood recipe");
        supplier.RemoveStock(forest, "glass", 1);
        Check(buyer.AddStock(capital, "glass", 1) == 0, "Glass bypassed the workshop");
        buyer.AdvanceDay();
        Check(buyer.LastProduction(capital, "craft") == 1 && buyer.SellStock(capital, "glass") == 0 &&
              supplier.BuyStock(forest, "glass") == 0, "Glass did not reach Tiel crafts exactly once");
        Console.WriteLine("PASS EXP2 chains: logs -> lumber -> furniture; silica -> glass transfer -> crafts, no wood substitute");
    }

    public static void Yield(Balance live)
    {
        SingleInput(live);
        Chains(live);
        const string city = "weidenfeld";
        var market = Isolate(live, city, "meat").Market;
        Check(market.DailyProduction(city, "meat") >= 3, "Need capacity for a full batch");
        market.AddStock(city, "livestock", 1);
        market.AdvanceDay();
        Check(market.LastProduction(city, "meat") == 3 && market.SellStock(city, "livestock") == 0,
            "One livestock must produce exactly three meat and exhaust the input");
        market.AdvanceDay();
        Check(market.LastProduction(city, "meat") == 0, "Livestock consumed twice");
        Console.WriteLine("PASS EXP2 livestock: 1 -> 3 meat, then 0 without restocking.");
    }
}
