using Muyeok.Core;

static partial class WarChecks
{
    static void Matching(Balance rules)
    {
        Market WithAllies(params string[][] allies) => new(rules with {
            WarCycle = rules.WarCycle! with { InitialAlliances = allies } });
        var m = WithAllies([West, Empire], [Empire, South]);
        m.DeliverFood("tiel", 3700);
        Days(m, 3);
        Check(m.ExportWars() == null && m.RealmFood(Empire) == 3700 && m.RallyRumor(Empire), "all neighbours allied");
        m = WithAllies([West, Empire]);
        m.DeliverFood("tiel", 3700);
        m.DeliverFood("tamast", 150);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: Empire, Defender: South } }], "skip least filled ally");
        m = WithAllies([West, Empire], [South, Empire]);
        m.DeliverFood("lamarche", 500);
        m.AdvanceDay();
        Check(m.ExportWars() == null && m.Roads.Step("tamast", "beaumarche", 1), "offroad not a neighbour");
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: West, Defender: South, DefenderFill: 0 } }], "built link");
        Console.WriteLine("PASS no opponent retains food; alliances both orders, new direct road, empty defender");

        m = WithAllies();
        m.DeliverFood("tamast", 400);
        m.DeliverFood("lamarche", 500);
        m.DeliverFood("tiel", 3699);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: South, Defender: Empire } }], "fullest attacker first");
        Days(m, 509);
        Check(m.ExportWars() is [{ Phase: WarPhase.Postwar, DaysLeft: 1 }] && m.RealmFood(West) == 500,
            "waiting across tension, war and postwar");
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: West, Defender: Empire, DefenderFill: 0 } }],
            "use first day of peace");
        m = WithAllies();
        m.DeliverFood("tamast", 200);
        m.DeliverFood("lamarche", 500);
        m.DeliverFood("tiel", 3700);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: West, Defender: Empire } }], "tied attackers, no reuse");
        m = WithAllies();
        m.DeliverFood("tiel", 3700);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: Empire, Defender: West } }], "two zeros tie despite unequal needs");
        var cities = new Dictionary<string, City>(rules.Cities);
        cities["kornfeld"] = cities["kornfeld"] with { Realm = "abus" };
        m = new Market(rules with { Cities = cities });
        m.DeliverFood("tamast", 400);
        m.DeliverFood("lamarche", 500);
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Opening: { Attacker: South, Defender: "abus" } },
            { Opening: { Attacker: West, Defender: Empire } }], "disjoint pairs same day");
        Console.WriteLine("PASS attacker and defender tie order, busy exclusion, first day back, disjoint pairs");
    }
}
