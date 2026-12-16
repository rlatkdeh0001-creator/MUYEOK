using Muyeok.Core;

static partial class WarChecks
{
    const string Empire = "tiel_empire", West = "aquitania", South = "morkia";
    static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidDataException(label);
    }

    static void Start(Balance b)
    {
        var m = new Market(b);
        m.DeliverFood("lamarche", 10_000_000);
        m.DeliverFood("tamast", 10_000_000);
        m.AdvanceDay();
        Check(m.ExportWars() is null, "two non-neighbours, neither may start");
        m.DeliverFood("tiel", 10_000_000);
        Check(m.ExportWars() is null, "sale cannot start tension before daily tick");
        m.AdvanceDay();
        Check(m.ExportWars() is [{ Phase: WarPhase.Tension, DaysLeft: 90 }],
            "a single full adjacent pair must enter 90-day tension");
        Console.WriteLine("PASS daily adjacent peaceful pair only; exact W1 opening length");
    }

    static int Main(string[] args)
    {
        try
        {
            var live = Balance.Load(args.Single());
            Check(live.WarCycle is { Auto: false }, "release auto disabled");
            var b = live with { WarCycle = live.WarCycle! with { Auto = true } };
            Start(b);
            Sales(b);
            Boundaries(b);
            Rumors(b);
            Markets(b);
            Storage(live, b);
            ReplayCases(b);
            Precision(b);
            MixedPrecision(b, args.Single());
            ForeignFood(b);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine($"FAIL W2: {e}"); return 1; }
    }
}
