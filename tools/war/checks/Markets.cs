using Muyeok.Core;

static partial class WarChecks
{
    static void Markets(Balance live)
    {
        var e = live.PriceModel.Events!;
        var tension = e.Events["tension"];
        Check(tension.Name == "전운" && tension.Roll == "tension", "named non-random event");
        foreach (var (good, data) in live.Goods)
        {
            var important = data.Class is "식료품" or "무기류" or "총포류" or "의약품";
            Check(tension.Mult(data.Class, good, true) == (important ? 1.1 : 1) &&
                tension.Mult(data.Class, good, false) == (important ? 1.2 : data.Category == 4 ? 0.9 : 1), good);
        }
        var b = Fixed(live) with { PriceModel = live.PriceModel with { Noise = null,
            Events = e with { Events = new() { ["tension"] = tension } } } };
        var test = new Market(b, 7);
        var control = new Market(b with { WarCycle = b.WarCycle! with { Auto = false } }, 7);
        Check(control.TryStartTension(Empire, West) && test.TryStartTension(Empire, West), "same W1 fronts");
        Days(test, 15); Days(control, 15);
        Check(test.RngState == control.RngState && !control.ActiveEvents.Any(), "tension does not roll");
        Check(test.Price("kornfeld", "grain") > control.Price("kornfeld", "grain") &&
            test.Price("eisenburg", "grain") > control.Price("eisenburg", "grain") &&
            test.Price("tiel", "spice") < control.Price("tiel", "spice") &&
            test.Price("tamast", "spice") == control.Price("tamast", "spice"), "real prices with identical W1 flow");
        Console.WriteLine("PASS all price targets; same W1 fronts, higher actual food, lower luxury, neutral unchanged, same RNG");

        b = Fixed(live) with { WarCycle = live.WarCycle! with { GaugeThresholdDays = 0.5, RumorFillRatio = 0.6 } };
        var s = new Simulation(b, "tamast");
        var m = s.Market;
        m.DeliverFood("lamarche", 150);
        Check(m.RallyRumor(West) && !s.RumorPool().Any(r => r.Kind == "rally"), "custom trigger; no off-road rumours");
        m.DeliverFood("lamarche", 100);
        m.DeliverFood("tamast", 100);
        m.AdvanceDay();
        Check(m.ExportWars() is null && m.Roads.Step("tamast", "beaumarche", 1) &&
            s.RumorPool().Any(r => r.Kind == "rally" && r.Place == West), "new direct road updates inn immediately");
        m.AdvanceDay();
        Check(m.ExportWars() is [{ A: West, B: South }], "new neighbour next check");
        Console.WriteLine("PASS non-default fraction and T, opened road changes rumour reach and eligible pair");

        // A fourth realm in this fixture permits two non-overlapping matches on the same day.
        var cities = new Dictionary<string, City>(b.Cities);
        cities["kornfeld"] = cities["kornfeld"] with { Realm = "abus" };
        m = new Market(b with { Cities = cities });
        foreach (var city in new[] { "lamarche", "tiel", "kornfeld", "tamast" }) m.DeliverFood(city, 10000);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ A: "abus", B: South }, { A: West, B: Empire }], "two disjoint pairs same tick");
        Console.WriteLine("PASS independent pairs can start together, shared realms cannot");
    }
}
