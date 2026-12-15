using System.Text.Json;
using Muyeok.Core;

internal static partial class Exp2Measure
{
    // Mirror tests/Program.cs:12–18,759,823–827. No test imports, user files or timing in economy runs.
    static int Offline19(Balance configured, bool measure)
    {
        const string city = "kornfeld";
        const ulong seed = 7;
        const int days = 21_600;
        var live = configured with { Schedule = new(), CargoMerge = new() };
        var rules = live with {
            PriceModel = live.PriceModel with { Noise = null, Events = null },
            Population = live.Population with { Growth = null },
            Rivals = live.Rivals, Player = live.Player with { StartingCash = 1_000_000m } };
        var conditions = new {
            city, seed, days, level = rules.RivalDifficulty, rivals = rules.Rivals.Length,
            playerCash = rules.Player.StartingCash, rivalCash = rules.Rivals.Single().StartingCash,
            noise = rules.PriceModel.Noise != null, events = rules.PriceModel.Events != null,
            growth = rules.Population.Growth != null, monsters = rules.Encounters.ChancePerDay.Values.Any(x => x > 0),
            schedule = rules.Schedule.Enabled, offlineBatch = rules.Schedule.OfflineBatch, cargoMerge = rules.CargoMerge.Enabled
        };
        Check(conditions.level == "normal" && conditions.rivalCash == live.Player.StartingCash && conditions.monsters,
            "Unexpected #19 difficulty, opening cash or monster rules");
        if (!measure)
        {
            Console.WriteLine(JsonSerializer.Serialize(conditions));
            return 0;
        }
#if DEBUG
        // Independent process: same 2-year idle lead-in for both builds, not the complete test suite.
        var warmup = new Simulation(rules, city, 2026);
        for (var i = 0; i < 720; i++) warmup.AdvanceDay();
        var offline = new Simulation(rules, city, seed);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        offline.CatchUp(days);
        watch.Stop();
        var seconds = watch.Elapsed.TotalSeconds;
        var pass = offline.Day == days && !offline.Bankrupt && seconds < 20;
        Console.WriteLine(JsonSerializer.Serialize(new { conditions, seconds, pass, elapsedDays = offline.Day,
            horses = offline.Rivals.Single().Sim.Animals, worldCities = rules.Cities.Count, build = "Debug" }));
        return pass ? 0 : 1;
#else
        throw new InvalidOperationException("#19 timing requires Debug");
#endif
    }
}
