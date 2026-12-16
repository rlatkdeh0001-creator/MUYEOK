using Muyeok.Core;

static partial class WarChecks
{
    static void Effects(Balance rules)
    {
        var events = rules.PriceModel.Events!;
        var tension = events.Events["tension"];
        Check(tension.Name == "전운" && tension.Roll == "tension", "named non-random event");
        foreach (var (good, data) in rules.Goods)
        {
            var important = data.Class is "식료품" or "의약품" or "무기류" or "총포류";
            Check(tension.Mult(data.Class, good, true) == (important ? 1.1 : 1) &&
                tension.Mult(data.Class, good, false) == (important ? 1.2 : data.Category == 4 ? 0.9 : 1), good);
        }
        var b = rules with { PriceModel = rules.PriceModel with { Noise = null,
            Events = events with { Events = new() { ["tension"] = tension } } } };
        var world = new Simulation(b, "kornfeld", 7);
        var other = new Simulation(b with { WarCycle = b.WarCycle! with { EmpireOffenseDebuff = 1 } }, "kornfeld", 7);
        var control = new Simulation(b with { WarCycle = b.WarCycle! with { Auto = false } }, "kornfeld", 7).Market;
        Check(control.RngState == world.Market.RngState, "matched market seed");
        control.AdvanceDay();
        Check(control.TryStartTension(Empire, West), "W1 control");
        Days(control, 15);
        foreach (var sim in new[] { world, other })
        {
            sim.Market.DeliverFood("tiel", 3700);
            sim.CatchUp(16);
        }
        var test = world.Market;
        Check(world.Save() == other.Save() && test.RngState == control.RngState && !control.ActiveEvents.Any(),
            $"debuff inert, no roll: same save={world.Save() == other.Save()}, RNG={test.RngState}/{control.RngState}, control events={control.ActiveEvents.Count}");
        Check(test.Price("kornfeld", "grain") > control.Price("kornfeld", "grain") &&
            test.Price("eisenburg", "grain") > control.Price("eisenburg", "grain") &&
            test.Price("tiel", "spice") < control.Price("tiel", "spice") &&
            test.Price("tamast", "spice") == control.Price("tamast", "spice"), "tension effects");
        Console.WriteLine("PASS automatic empire attack prices, W1 fronts, same RNG, no W3 debuff applied");
    }
}
