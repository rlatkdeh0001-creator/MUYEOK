using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Muyeok.Core;

// Run from repo root. Start a fresh process per case; never save into the player's profile.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var scenario = args[0];
var days = int.Parse(args[1]);
var data = Balance.Load(Path.Combine(args[2], "balance-data", "p0_economy.json"));
var level = scenario is "easy" or "normal" or "hard" or "master" ? scenario : "normal";
var basis = scenario == "base" ? data : data.WithRivalDifficulty(level);
var rules = basis with { Player = basis.Player with { StartingCash = 1_000_000m } };
if (scenario != "live")
    rules = rules with { PriceModel = rules.PriceModel with { Noise = null, Events = null },
        Population = rules.Population with { Growth = null } };
else if (rules.PriceModel.Noise == null || rules.PriceModel.Events == null || rules.Population.Growth == null)
    throw new InvalidOperationException("Missing live rules");
if (scenario == "five")
{
    var otherCities = new[] { "tiel", "salzbrueck", "lamarche", "holzhafen" };
    var first = rules.Rivals.Single();
    rules = rules with { Rivals = new[] { first }.Concat(otherCities.Select((c, i) => first with
        { Id = $"test_{i}", Name = $"Test {i}", StartCity = c })).ToArray() };
}
if (rules.Schedule.Enabled || rules.Schedule.OfflineBatch || rules.CargoMerge.Enabled)
    throw new InvalidOperationException("Baseline must use daily markets and original prices");

Simulation NewWorld(ulong seed)
{
    var sim = new Simulation(rules, "kornfeld", seed);
    if (scenario == "auto")
    {
        // Same power-20 fixture as AutoRouteTest.Party, but only the player's herd changes.
        var power = rules.Encounters.Power;
        var horses = (int)Math.Ceiling((rules.AutoTrade!.UnlockPower - power.PerPerson) / (double)power.PerHorse);
        var save = JsonSerializer.Deserialize<SaveData>(sim.Save())!;
        sim = Simulation.Load(rules, JsonSerializer.Serialize(save with { Horses = Enumerable.Repeat("normal", horses).ToList() }));
        string[] line = ["kornfeld", "tiel", "salzbrueck"];
        if (!sim.ConfigureAutoTrade("auto", line.Select(city => new AutoStop(city, new(), new())).ToList()) || !sim.StartAutoTrade())
            throw new InvalidOperationException("Cannot start auto route");
    }
    return sim;
}
NewWorld(2026).CatchUp(720);
var run = NewWorld(7);
using var process = Process.GetCurrentProcess();
var watch = new Stopwatch();
var cpu = process.TotalProcessorTime;
var n0 = GC.CollectionCount(0);
var n1 = GC.CollectionCount(1);
var n2 = GC.CollectionCount(2);
var bytes = GC.GetTotalAllocatedBytes(true);
var paused = GC.GetTotalPauseDuration();
watch.Start();
run.CatchUp(days);
watch.Stop();
paused = GC.GetTotalPauseDuration() - paused;
bytes = GC.GetTotalAllocatedBytes(true) - bytes;
n0 = GC.CollectionCount(0) - n0;
n1 = GC.CollectionCount(1) - n1;
n2 = GC.CollectionCount(2) - n2;
cpu = process.TotalProcessorTime - cpu;
if (run.Day != days || run.Bankrupt || run.Rivals.Count != (scenario == "five" ? 5 : 1) ||
    (scenario == "auto" && (!run.AutoTradeRunning || run.AutoLaps < 1)))
    throw new InvalidOperationException($"Incomplete {scenario}: day={run.Day}, bankrupt={run.Bankrupt}, laps={run.AutoLaps}");
var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(run.Save())));
Console.WriteLine($"CASE scenario={scenario} cities={rules.Cities.Count} days={run.Day} seconds={watch.Elapsed.TotalSeconds:F6} cpu={cpu.TotalSeconds:F6} bytes={bytes} gen0={n0} gen1={n1} gen2={n2} pauseMs={paused.TotalMilliseconds:F4} pausePct={100 * paused.TotalSeconds / watch.Elapsed.TotalSeconds:F5} server={GCSettings.IsServerGC} latency={GCSettings.LatencyMode} rivals={run.Rivals.Count} active={run.Rivals.Count(r => !r.Bankrupt)} laps={run.AutoLaps} growth={run.Market.GrowthLog.Count} sha={hash}");