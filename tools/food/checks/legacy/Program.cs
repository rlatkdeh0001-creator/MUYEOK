// Compile as the only entry point against each core separately, in isolated archives.
using Muyeok.Core;
using System.Security.Cryptography;
using System.Text;

var rules = Balance.Load("balance-data/p0_economy.json");
var write = args[0] == "write";
if (!write && args[0] != "read") throw new ArgumentException("write|read");
foreach (var mode in new[] { "auto", "profit", "manual" })
{
    var path = Path.Combine(args[1], mode + ".json");
    var party = AutoRouteTest.Party(rules, 20, origin: "tiel");
    if (write)
    {
        var start = new AutoStop("tiel", new(), new());
        if (!party.ConfigureAutoTrade(mode, [start, new("tamast", new(), new())]) || !party.StartAutoTrade())
            throw new InvalidOperationException("start route");
        party.CatchUp(3.5);
        using var file = File.Open(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(Encoding.UTF8.GetBytes(party.Save()));
    }
    var json = File.ReadAllText(path);
    var sim = Simulation.Load(party.Rules, json);
    if (sim.Save() != json || !sim.AutoTradeRunning || sim.AutoMode != mode || sim.Day != 3 ||
        sim.LegIndex != 0 || sim.AutoCursor != 1 || sim.Destination != "tamast" || sim.LegKmElapsed <= 0)
        throw new InvalidDataException("in-transit round trip");
    var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
    Console.WriteLine($"PASS {args[0]} {mode} v4 SHA256={hash}");
    if (write) continue;
    var live = Simulation.Load(party.Rules, json);
    sim.CatchUp(100);
    live.AdvanceTime(100);
    if (sim.Save() != live.Save() || sim.Day != 103 || sim.Bankrupt || sim.AutoLaps == 0 ||
        !sim.AutoBook.Any(l => l.Cities.Values.Any(m => m.Food > 0)))
        throw new InvalidDataException("continued automatic route");
    Console.WriteLine($"PASS {mode} same saved journey, live and offline agree after 100 more days, laps={sim.AutoLaps}");
}
