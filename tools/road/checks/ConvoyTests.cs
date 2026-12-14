using Muyeok.Core;

internal static partial class TierTests
{
    public static void Convoys(Balance live)
    {
        const string a = "lindenau", b = "nordheim";
        var km = Edge(new Simulation(live,a),a,b).Km;
        var rival = live.Rivals.Single() with { StartCity = a };
        var rules = Timed(live) with {
            RivalMeet = null,
            Travel = live.Travel with { BaseKmPerDay = 2 * km },
            Rivals = [rival, rival with { Id = "other" }]
        };
        // The threshold is two crossings away, not one. Either order of the rival list
        // must place the opening at the second arrival (1.25), not at the end of this step.
        foreach (int first in new[] {0,1})
        {
            var owner = new Simulation(rules,b);
            for (int i=0; i<28; ++i) owner.Market.Roads.Progress!.Cross(a,b,0);
            var changes = new List<RoadUpgrade>();
            owner.Market.Roads.Upgraded += changes.Add;
            owner.AdvanceTime(.125);
            Check(owner.Rivals[first].Sim.BeginDirectTravel(b), "first rival departure");
            owner.AdvanceTime(.125);
            Check(owner.Rivals[1-first].Sim.BeginDirectTravel(b), "second rival departure");
            owner.AdvanceTime(.375);
            Check(owner.BeginDirectTravel(a), "opposite direction departure");
            owner.CatchUp(.75);
            Check(changes.SequenceEqual([new RoadUpgrade(1,a,b,"dirt")]) &&
                owner.Rivals.All(r => r.Sim.CityId == b && r.Sim.Destination == null), "two rival arrivals");
            Near(owner.RemainingKm, km / 8, "opposite way after rival crossings 29 and 30");
            Near(owner.RemainingTravelDays, .0625, "ETA after two rivals");
        }
        // The opening and the day tick coincide. Both speed and crossing count must be stable.
        var tied = new Simulation(rules,b);
        for (int i=0; i<29; ++i) tied.Market.Roads.Progress!.Cross(b,a,0);
        var events = new List<RoadUpgrade>();
        tied.Market.Roads.Upgraded += events.Add;
        foreach (var r in tied.Rivals) Check(r.Sim.BeginDirectTravel(b), "simultaneous start");
        tied.AdvanceTime(.5);
        Check(tied.BeginDirectTravel(a), "opposite departure for day boundary");
        tied.AdvanceTime(.625);
        Check(events.SequenceEqual([new RoadUpgrade(1,a,b,"dirt")]), "tied arrivals must open once on day 1");
        Near(tied.RemainingKm, km/4, "arrival at exact day boundary");
        Console.WriteLine("PASS R2 convoys: crossings 29+30 in one step, both rival orders, opposite direction, tied day and arrivals");
        var winterRules = rules with { PriceModel = live.PriceModel };
        foreach (var stagger in new[] { -1, 0, 1 })
        foreach (var parts in new[] { 1, 2, 16 })
        {
            var frost = new Simulation(winterRules, b);
            for (var i=0; i<29; ++i) frost.Market.Roads.Progress!.Cross(a,b,0);
            frost.Market.StartEvent("tiel_empire", "harsh_winter", 1);
            var openings = new List<RoadUpgrade>();
            frost.Market.Roads.Upgraded += openings.Add;
            Check(frost.BeginDirectTravel(a), "winter owner departure");
            for (var i=0; i<2; ++i)
                if (i != stagger) Check(frost.Rivals[i].Sim.BeginDirectTravel(b), "winter rival departure");
            Near(frost.RemainingTravelDays, 1/.7, "winter duration");
            if (stagger >= 0)
            {
                frost.AdvanceTime(.125);
                Check(frost.Rivals[stagger].Sim.BeginDirectTravel(b), "winter late departure");
            }
            for (var i=0; i<parts; ++i) frost.AdvanceTime((stagger < 0 ? 1 : .875) / parts);
            Console.WriteLine($"R2 winter parts={parts} late={stagger} day={frost.Day} openings={openings.Count} remaining={frost.RemainingKm:R},{frost.Rivals[0].Sim.RemainingKm:R},{frost.Rivals[1].Sim.RemainingKm:R}");
            Check(frost.Day == 1 && openings.Count == 0 && Edge(frost,a,b).Offroad &&
                frost.Market.Roads.Progress!.Passages(a,b)==29, "winter ending retroactively opened a road");
            Near(frost.RemainingKm,.3*km,"player travelled at old winter speed");
            for (var i=0; i<2; ++i)
                Near(frost.Rivals[i].Sim.RemainingKm,(1-.7*(i==stagger ? .875 : 1))*km,"rival travelled at old winter speed");
            frost.AdvanceTime(.3 - 1e-6);
            Check(openings.Count == 0, "winter early opening");
            frost.AdvanceTime(2e-6);
            Check(openings.SequenceEqual([new RoadUpgrade(1,a,b,"dirt")]), "winter late or duplicate opening");
            if (stagger >= 0) Near(frost.Rivals[stagger].Sim.RemainingKm, (.7*.125 - 2e-6)*km, "late rival post-thaw movement");
        }
        Console.WriteLine("PASS R2 winter end: previous speed to tick, then thaw, then opening; both rival orders and split");
    }
}
