using Muyeok.Core;
using System.Text.Json.Nodes;

static partial class WarChecks
{
    static void ReplayCases(Balance live)
    {
        var failures = new List<string>();
        void Run(string name, Action test)
        {
            try { test(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { failures.Add(name); Console.WriteLine($"FAIL {name}: {e}"); }
        }
        var b = Fixed(live);
        Run("second tension after save: both clocks and actual recovery draws", () => {
            var events = b.PriceModel.Events!;
            var rules = b with { PriceModel = b.PriceModel with { Noise = null,
                Events = events with { Events = new() { ["tension"] = events.Events["tension"] } } } };
            var s = new Simulation(rules, "kornfeld", 42);
            void Fill()
            {
                s.Market.DeliverFood("tamast", 10_000_000);
                s.Market.DeliverFood("tiel", 10_000_000);
            }
            Fill();
            for (int i = 0; i < 511; i++) s.AdvanceDay();
            Check(s.Day == 511 && s.Market.ExportWars() == null, "cycle one ended");
            Fill();
            var text = s.Save();
            var copy = Simulation.Load(rules, text);
            Check(copy.Save() == text, "before second start");
            s.AdvanceDay(); copy.AdvanceDay();
            static string Keys(Simulation sim) => string.Join(",", sim.Market.ExportStock().Keys.Where(k => k.StartsWith("E|")));
            var order = Keys(s) + " vs " + Keys(copy);
            var sameStart = s.Save() == copy.Save();
            for (int i = 0; i < 90; i++) { s.AdvanceDay(); copy.AdvanceDay(); }
            var x = s.Market.ExportStock(); var y = copy.Market.ExportStock();
            var keys = x.Keys.Where(k => k.StartsWith("R|")).ToArray();
            var changed = keys.Where(k => x[k] != y[k]).Select(k => $"{k} {x[k]} vs {y[k]}").ToArray();
            Check(s.Day == 602 && keys.Any(k => k.Contains("|tamast|")) && keys.Any(k => k.Contains("|tiel|")) &&
                s.Market.PhaseBetween(Empire, South) == WarPhase.War && !changed.Any() && sameStart && s.Save() == copy.Save(),
                $"D512 {order}; D602 recovery differences={changed.Length} {changed.FirstOrDefault()}");
        });
        Run("paid topic with road hints disabled, same-day insert and save", () => {
            var rules = b with { Travel = b.Travel with { Progression = b.Travel.Progression! with { RumorFraction = null } } };
            var s = new Simulation(rules, "montroche", 42);
            s.Market.StartEvent(West, "plague", 30);
            Check(s.HearRumors().Rumors is [{ Kind: "event", Subject: "plague" }], "first drink must be plague");
            s.Market.DeliverFood("lamarche", (int)Math.Ceiling(s.Market.RealmThreshold(West) * rules.WarCycle!.RumorFillRatio));
            foreach (var sim in new[] { s, Simulation.Load(rules, s.Save()) })
            {
                var cash = sim.Cash;
                var news = sim.HearRumors().Rumors.Single();
                Check(news.Kind == "rally" && news.Place == West && sim.Cash == cash - rules.Rumors.Fee,
                    "expected first unread rally, got " + news);
                var restored = Simulation.Load(rules, sim.Save());
                Check(!restored.HearRumors().Rumors.Any(r => r.Kind == "rally" || r.Subject == "plague"), "duplicate topic");
            }
        });
        Run("two missing tension clocks rejected, W1 manual pair accepted", () => {
            var legacy = new Simulation(b with { WarCycle = b.WarCycle! with { Auto = false } }, "kornfeld", 42);
            Check(legacy.Market.TryStartTension(Empire, South), "manual pair");
            var old = legacy.Save();
            Check(Simulation.Load(b, old).Save() == old, "old manual pair");
            var s = new Simulation(b, "kornfeld", 42);
            s.Market.DeliverFood("tamast", 10_000_000);
            s.Market.DeliverFood("tiel", 10_000_000);
            s.CatchUp(30);
            var root = JsonNode.Parse(s.Save())!;
            foreach (var side in new[] { South, Empire })
                foreach (var id in new[] { "E", "ET" })
                    Check(root["MarketStock"]!.AsObject().Remove($"{id}|{side}|tension"), "delete fixture clock");
            try { Simulation.Load(b, root.ToJsonString()); }
            catch (InvalidDataException) { return; }
            throw new InvalidDataException("both clocks absent but W2 tension loaded");
        });
        Run("highest accepted gauge remains loadable after more credit", () => {
            var s = new Simulation(b, "kornfeld", 42);
            s.Market.DeliverFood("tamast", 1);
            var root = JsonNode.Parse(s.Save())!;
            const long limit = long.MaxValue - int.MaxValue;
            root["RealmFood"]![0]!["Units"] = limit;
            s = Simulation.Load(b, root.ToJsonString());
            s.Market.DeliverFood("tamast", 1);
            var text = s.Save();
            var restored = Simulation.Load(b, text);
            Check(restored.Market.RealmFood(South) >= limit && restored.Save() == text, "upper bound not preserved");
        });
        Check(failures.Count == 0, $"replay failures: {failures.Count}");
    }
}
