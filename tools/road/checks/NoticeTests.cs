using Muyeok.Core;

internal static partial class TierTests
{
    public static void Hints(Balance live)
    {
        var rules = Timed(live) with {
            Travel = live.Travel with { Progression = live.Travel.Progression! with { NpcPoints = 0 } },
            Player = live.Player with { StartingCash = 1_000_000m }
        };
        const string a = "kornfeld", b = "mittelfeld", c = "ostheim";
        // A local sale can insert a road ahead of the one just heard without advancing the day.
        var seller = new Simulation(rules,b);
        Check(seller.Trade("grain",true,1).Allowed && seller.BeginDirectTravel(a), "R3 before-sale trip");
        seller.AdvanceTime(seller.RemainingTravelDays + 1e-6);
        seller = SeedGauges(seller,(b,28000),("lerchenfeld",28001));
        var earlier = new Rumor("road",b,"gravel",0,0);
        var later = new Rumor("road","lerchenfeld","gravel",0,0);
        Check(seller.CityId == a && seller.HearRumors().Rumors.Single() == later, "R3 first drink before sale");
        foreach (var run in new[] { seller, RoundTrip(seller) })
        {
            var day = run.Day;
            Check(run.Trade("grain",false,1,allowLoss:true).Allowed && run.RumorPool().Take(2).SequenceEqual([earlier,later]),
                "R3 real sale did not insert a new first hint");
            foreach (var branch in new[] {run,RoundTrip(run)})
            {
                var before = branch.Cash;
                var clue = branch.HearRumors().Rumors.Single();
                Check(clue == earlier && branch.Day == day && branch.Cash == before - branch.Rules.Rumors.Fee,
                    $"R3 newly inserted {b} hint skipped: heard {clue}");
                var loaded = RoundTrip(branch);
                Check(loaded.HearRumors().Rumors.All(r => r.Kind != "road"), "R3 repeated old hint after sale and reload");
                loaded.AdvanceDay();
                Check(loaded.HearRumors().Rumors.Single() == earlier, "R3 should reset heard hints on next day");
            }
        }
        Console.WriteLine("PASS R3 same-day drink, imported sale, inserted hint heard once before/after reload, day reset");
        // A pre-R3 v4 cursor counts only events and prices, even with enough traffic for a hint.
        var quotes = rules with { Rumors = rules.Rumors with { Threshold = -1 } };
        var r2 = quotes with { Travel = quotes.Travel with { Progression = quotes.Travel.Progression! with { RumorFraction = null } } };
        var prior = SeedGauges(new Simulation(r2, a), (b, 28001));
        var prices = prior.RumorPool();
        Check(prices.Count >= 2 && prices.All(p => p.Kind is "shortage" or "glut") &&
            prior.HearRumors().Rumors.Single() == prices[0], "R3 pre-hint inn fixture");
        var old = prior.Save();
        Check(!old.Contains("\"HeardRumors\"") && RoundTrip(prior).HearRumors().Rumors.Single() == prices[1],
            "R3 changed inactive R2 cursor or save");
        var migrated = Simulation.Load(quotes, old);
        Check(migrated.Save() == old && migrated.HearRumors().Rumors.Single() == earlier,
            "R3 changed old v4 on load or counted an unheard road hint");
        Check(RoundTrip(migrated).HearRumors().Rumors.Single() == prices[1], "R3 repeated the first price from a pre-hint v4 save");
        Console.WriteLine("PASS R3 pre-hint v4: unchanged R2 cursor and immediate resave, new hint before next unheard price");
        // An R2 save with one price heard. Before the next drink a rival opens the border,
        // making an event in a previously disconnected realm the new first item.
        const string west = "beaumarche", south = "tamast";
        var border = quotes with {
            PriceModel = live.PriceModel, RivalMeet = null,
            Rivals = [live.Rivals.Single() with { StartCity = south }],
            Rumors = quotes.Rumors with { CapitalWorldChance = 0 },
            Travel = quotes.Travel with { BaseKmPerDay = 10000 }
        };
        var preHints = border with { Travel = border.Travel with { Progression = border.Travel.Progression! with { RumorFraction = null } } };
        var port = new Simulation(preHints, west, 2026);
        for (int i = 0; i < 29; ++i) port.Market.Roads.Progress!.Cross(west,south,0);
        port.Market.StartEvent("morkia", "plague", 5);
        var quote = port.HearRumors().Rumors.Single();
        Check(quote.Kind is "shortage" or "glut" && port.Rivals.Single().Sim.BeginDirectTravel(west), "price before rival opens border");
        var legacy = port.Save();
        var arriving = Simulation.Load(border, legacy);
        Check(!legacy.Contains("\"HeardRumors\"") && arriving.Save()==legacy, "preserve legacy cursor on immediate resave");
        arriving.AdvanceTime(arriving.Rivals.Single().Sim.RemainingTravelDays+1e-6);
        var changed = arriving.RumorPool();
        Check(arriving.Day == 0 && Edge(arriving,west,south).Tier == "dirt" && changed.Contains(quote) &&
            changed[0] is { Kind:"event", Place:"morkia", Subject:"plague" }, "rival did not insert event before price");
        foreach (var branch in new[] { arriving, RoundTrip(arriving) })
        {
            var remaining = changed.Where(r=>r!=quote).ToArray();
            var paid = branch.Cash;
            var replies = remaining.Select(_ => branch.HearRumors().Rumors.Single()).ToArray();
            Console.WriteLine($"R3 border: heard={quote}; expected={changed[0]}; first={replies[0]}; repeated={replies.Contains(quote)}; skipped={ !replies.Contains(changed[0]) }");
            Check(replies.SequenceEqual(remaining) && branch.Cash==paid-remaining.Length*border.Rumors.Fee &&
                branch.HearRumors().Rumors.Count==0, "legacy price repeated or new event skipped after border opened");
        }
        Console.WriteLine("PASS R3 pre-hint cursor: same-day opening after load, event before prices, no repeated price even after resave");
        // The R2 cursor belongs to the last inn, not necessarily the caravan's current town.
        var away = new Simulation(preHints, west, 2026);
        for (int i = 0; i < 29; ++i) away.Market.Roads.Progress!.Cross(west,south,0);
        away.Market.StartEvent("morkia", "plague", 5);
        var oldQuote = away.HearRumors().Rumors.Single();
        Check(oldQuote == quote && away.BeginDirectTravel("lamarche"), "R2 leave last inn");
        away.AdvanceTime(away.RemainingTravelDays + 1e-6);
        Check(away.Day == 0 && away.CityId == "lamarche" && away.Rivals.Single().Sim.BeginDirectTravel(west), "R2 in another town");
        var awaySave = away.Save();
        var visiting = Simulation.Load(border, awaySave);
        Check(!awaySave.Contains("\"HeardRumors\"") && visiting.Save() == awaySave, "immediate resave away from last inn");
        visiting.AdvanceTime(visiting.Rivals.Single().Sim.RemainingTravelDays + 1e-6);
        foreach (var back in new[] {visiting, RoundTrip(visiting)})
        {
            Check(Edge(back,west,south).Tier == "dirt" && back.BeginDirectTravel(west), "return after opening");
            back.AdvanceTime(back.RemainingTravelDays + 1e-6);
            var poolBack = back.RumorPool();
            Check(back.Day == 0 && back.CityId == west && poolBack.Contains(oldQuote) && poolBack[0] == changed[0], "same day last inn and new event");
            foreach (var branch in new[] {back, RoundTrip(back)})
            {
                var left = poolBack.Where(r => r != oldQuote).ToArray();
                var cost = branch.Cash;
                var replies = left.Select(_ => branch.HearRumors().Rumors.Single()).ToArray();
                Console.WriteLine($"R3 return to inn: first={replies[0]}; repeated={replies.Contains(oldQuote)}; skipped={!replies.Contains(poolBack[0])}");
                Check(replies.SequenceEqual(left) && branch.Cash == cost - left.Length * border.Rumors.Fee &&
                    branch.HearRumors().Rumors.Count == 0, "old cursor rebound to changed list while away from last inn");
            }
        }
        Console.WriteLine("PASS R3 legacy cursor: frozen at load even away from last inn; same-day return after opening");
        // Exercise the same inn with survey-only (v3) and tier-only (R1) travel rules.
        foreach (var travel in new[] { new TravelRules(rules.Travel.BaseKmPerDay, rules.Travel.SizePenalty),
            rules.Travel with { Progression = null } })
        {
            var inactive = new Simulation(quotes with { Travel = travel }, a);
            var pool = inactive.RumorPool();
            Check(inactive.HearRumors().Rumors.Single() == pool[0] && !inactive.Save().Contains("\"HeardRumors\"") &&
                RoundTrip(inactive).HearRumors().Rumors.Single() == pool[1], $"R3 changed inactive v{inactive.Rules.SaveVersion} inn");
        }
        Console.WriteLine("PASS R3 inactive v3/R1 travel rules: original drink order and cursor-only saves across reload");
        // Both inns mention Tiel and gravel, but they refer to different roads on the same day.
        var fast = rules with { Travel = rules.Travel with { BaseKmPerDay = 10000 } };
        var visitor = SeedGauges(new Simulation(fast, b), ("tiel", 28001));
        var tiel = new Rumor("road", "tiel", "gravel", 0, 0);
        Check(visitor.HearRumors().Rumors.Single() == tiel && visitor.BeginDirectTravel(c), "R3 first town visit");
        visitor.AdvanceTime(visitor.RemainingTravelDays + 1e-6);
        Check(visitor.Day == 0 && visitor.CityId == c && RoundTrip(visitor).HearRumors().Rumors.Single() == tiel,
            "R3 carried heard topics into a different town on the same day");
        Console.WriteLine("PASS R3 same-day town change: same neighbor and tier heard on both distinct roads after reload");
        static Rumor[] Roads(Simulation s) => s.RumorPool().Where(r => r.Kind == "road").ToArray();
        static void Drink(Simulation s, string other, string to)
        {
            var before = s.Cash;
            var rumor = new Rumor("road", other, to, 0, 0);
            Check(Roads(s).SequenceEqual([rumor]), $"R3 expected one local hint {s.CityId}/{other}/{to}");
            Check(s.HearRumors().Rumors.SequenceEqual([rumor]) && s.Cash == before - s.Rules.Rumors.Fee,
                "R3 expected one drink for a hint");
            Check(RoundTrip(s).HearRumors().Rumors.All(r => r.Kind != "road"), "R3 drink repeated after load");
        }
        foreach (var (from, to, at, points) in new[] { ("dirt", "gravel", 28000, 40001),
            ("gravel", "paved", 140000, 200001), ("paved", "imperial", 700000, 1000001) })
        {
            var sim = new Simulation(rules, a);
            while (Edge(sim, a, b).Tier != from) Step(sim, a, b, 1);
            var exact = SeedGauges(sim, (b,at));
            Check(Roads(exact).Length == 0, "R3 strict 70% boundary");
            var near = SeedGauges(sim, (a,1), (b,at));
            Drink(near, b, to);
            Check(Edge(near, a, b).Tier == from, "R3 hint changed the road");
            var high = SeedGauges(near, (b,points));
            Check(high.CatchUp(29).RoadChanges.Count == 0, "R3 reported an early promotion");
            Check(Edge(high,a,b).Tier == from && Roads(high).Single().Subject == to, "R3 hint missing before check");
            var report = high.CatchUp(1);
            Check(report.RoadChanges.Count(e => e.A == b && e.B == a && e.Tier == to && e.Day == 30) == 1 &&
                high.CatchUp(0).RoadChanges.Count == 0, "R3 missed or repeated promotion");
            Check(Edge(high,a,b).Tier == to && Roads(high).Length == 0, "R3 stale or max-tier hint");
        }
        var distant = SeedGauges(new Simulation(rules, "tiel"), ("tamast", 40001));
        Check(Roads(distant).Length == 0, "R3 capital leaked a distant hint");
        var sim2 = SeedGauges(new Simulation(rules,b), (c,1000001));
        Check(Roads(sim2).Length == 0, "R3 unbuilt hint used a city gauge");
        for (int i = 1; i <= 30; i++)
        {
            var destination = i % 2 == 1 ? c : b;
            Check(sim2.BeginDirectTravel(destination), "R3 crossing refused");
            var report = sim2.CatchUp(sim2.RemainingTravelDays + 1e-6);
            Check(report.RoadChanges.Count(e => e.A == b && e.B == c && e.Tier == "dirt") == (i == 30 ? 1 : 0),
                "R3 missing or repeated opening");
            Check(sim2.CityId == destination && sim2.Destination == null, "R3 missing arrival");
            var other = destination == b ? c : b;
            var hint = Roads(sim2).Where(r => r.Place == other).ToArray();
            Check(hint.Length == (i > 21 ? 1 : 0), $"R3 wrong passage hint at {i}");
            if (i == 30) Check(hint.Single().Subject == "gravel", "R3 did not switch to next threshold");
            if (i is > 21 and < 30) Check(hint.Single().Subject == "dirt", "R3 wrong opening hint");
            if (i == 22) Drink(sim2, c, "dirt");
        }
        Check(Edge(sim2,b,c).Tier == "dirt" && Roads(sim2).All(r => r.Subject != "dirt"), "R3 no opening");
        Console.WriteLine("PASS R3 local hints: exactly 70% silent, +1 heard, one drink, both directions, capital exclusion, 21/22/30 crossings and all promotion tiers");
        // No gauge seeding or debug promotion here. Follow real NPC and rival activity from day zero.
        var world = new Simulation(live, "tiel", 2026);
        world.DebugSetCash(1_000_000m);
        var heard = new Dictionary<(string, string), int>();
        for (int day = 0; day < 720; day++)
        {
            if (Roads(world).Any(r => !heard.ContainsKey((r.Place, r.Subject))))
            {
                foreach (var expected in world.RumorPool())
                {
                    var r = world.HearRumors().Rumors.Single();
                    Check(r == expected, "R3 paid inn order");
                    if (r.Kind == "road") heard.TryAdd((r.Place, r.Subject), world.Day);
                }
            }
            var changes = world.CatchUp(1).RoadChanges;
            foreach (var e in changes.Where(e => e.A == "tiel" || e.B == "tiel"))
            {
                var other = e.A == "tiel" ? e.B : e.A;
                if (!heard.TryGetValue((other,e.Tier), out var first)) continue;
                Check(first < e.Day && e.Day == world.Day && world.CatchUp(0).RoadChanges.Count == 0, "R3 hint timing");
                Console.WriteLine($"PASS R3 live local hint: tiel/{other} {e.Tier} day={first}, promotion day={e.Day}, same-day changes={changes.Count}");
                return;
            }
        }
        throw new Exception("R3 no natural hint followed by promotion");
    }
}
