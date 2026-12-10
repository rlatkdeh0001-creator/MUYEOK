namespace Muyeok.Core;

/// <summary>Where a caravan is on a road: the leg's cities in travel order and the km from the first one.</summary>
public readonly record struct RoadSpot(string A, string B, double Km, int RoadKm)
{
    private bool Forward => string.CompareOrdinal(A, B) <= 0;
    /// <summary>The road with its cities in a fixed order, so two caravans on one road can be compared.</summary>
    public string Road => Forward ? $"{A}|{B}" : $"{B}|{A}";
    /// <summary>Km from the first city of <see cref="Road"/>.</summary>
    public double Along => Forward ? Km : RoadKm - Km;
    /// <summary>+1 when moving away from the first city of <see cref="Road"/>, −1 when moving towards it.</summary>
    public int Heading => Forward ? 1 : -1;
}

/// <summary>A rival caravan met on the road, waiting for the player's choice (user decision 2026-12-10).
/// <see cref="RivalChoice"/> is what the rival chose when they met: "info" (it took the player's price news;
/// <see cref="Spied"/> cities) or "pass". A rival that chose to rob has already fought, so no choice is left.</summary>
public sealed record RivalMeet(string RivalId, string Name, string Near, double MyPower, double TheirPower, double WinChance,
    int MyRoom, int TheirCargo, int TheirAnimals, int TheirWagons, string RivalChoice, int Spied);

/// <summary>
/// Meeting rival caravans on the road (user decision 2026-12-10). Rival caravans travel the same roads at the same
/// moment as the player and are always shown on the map. When the player and a rival come within
/// <see cref="RivalMeetRules.ContactKm"/> on one road, they meet: the rival judges at once (rob, take the player's price
/// news, or let the player pass); unless it robbed, the player then picks rob, take its news or let it pass. Making no
/// choice until the two are out of reach again lets it pass. Robbing is a fight by power like a monster fight: the
/// winner takes the loser's goods, the loser loses a day. There is no other price for robbing for now (reputation
/// comes later).
/// </summary>
public sealed partial class Simulation
{
    private readonly HashSet<string> _meetContacts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _meetGaps = new(StringComparer.Ordinal);

    /// <summary>The rival caravan met on the road, waiting for the player's choice.</summary>
    public RivalMeet? PendingMeet { get; private set; }

    /// <summary>Where on a road this caravan is; null in a city.</summary>
    public RoadSpot? Spot => ActiveJourney is { } j
        ? new RoadSpot(j.Legs[_legIndex].A, j.Legs[_legIndex].B, j.Legs[_legIndex].StartOffset + LegKmElapsed, j.Legs[_legIndex].Road.Km)
        : null;

    /// <summary>Km per day along <see cref="RoadSpot.Road"/> (signed; 0 when stopped or in a city).</summary>
    private double Velocity => Spot is { } s ? s.Heading * TravelRate * Rules.Travel.BaseKmPerDay : 0;

    private bool WatchingRoads => _owner && Rules.RivalMeet is not null && ActiveJourney is not null && _rivals.Any(r => !r.Bankrupt);

    /// <summary>After every step of the clock the rivals live up to the same moment, then the roads are checked.
    /// The clock never passes a day boundary without its day tick, and the rivals finish their day there (TickRivals).</summary>
    private void AfterStep()
    {
        if (!_owner || _rivals.Count == 0) return;
        foreach (var rival in _rivals)
            if (!rival.Bankrupt) rival.Sim.AdvanceTo(_timeDays);
        if (Rules.RivalMeet is not null) CheckMeets();
    }

    private void CheckMeets()
    {
        var range = Rules.RivalMeet!.ContactKm;
        var me = Spot;
        foreach (var rival in _rivals)
        {
            var id = rival.Id;
            var them = rival.Bankrupt ? null : rival.Sim.Spot;
            if (me is not { } a || them is not { } b || a.Road != b.Road)
            {
                _meetGaps.Remove(id);
                if (_meetContacts.Contains(id)) EndContact(rival);
                continue;
            }
            var gap = a.Along - b.Along;
            // A long step (offline) can jump the two past each other: a change of side counts as meeting too.
            var crossed = _meetGaps.TryGetValue(id, out var before) && Math.Sign(before) * Math.Sign(gap) < 0;
            _meetGaps[id] = gap;
            var near = Math.Abs(gap) <= range;
            if (!_meetContacts.Contains(id))
            {
                if (!near && !crossed) continue;
                StartMeet(rival, a);
                if (!near) EndContact(rival);
            }
            else if (!near) EndContact(rival);
        }
    }

    /// <summary>The two are out of reach again (or one left the road): a choice not made lets the rival pass.</summary>
    private void EndContact(RivalCompany rival)
    {
        _meetContacts.Remove(rival.Id);
        if (PendingMeet is not { } meet || meet.RivalId != rival.Id) return;
        PendingMeet = null;
        _events.Add(new SimEvent("meet_passed", meet.Near, 0, 0) { Detail = rival.Name });
    }

    private void StartMeet(RivalCompany rival, RoadSpot me)
    {
        _meetContacts.Add(rival.Id);
        var them = rival.Sim;
        var near = me.Km <= me.RoadKm / 2.0 ? me.A : me.B;
        var win = Power / (Power + them.Power);
        _events.Add(new SimEvent("meet", near, 0, 0) { Detail = rival.Name });
        var choice = rival.JudgeMeet(this, 1 - win, Rules.RivalMeet!.RobShare);
        var spied = choice == "info" ? them.LearnFrom(this) : 0;
        rival.Books.Note(them.Day, "meet", near, choice, spied, 0, them.Cash);
        if (choice == "rob")
        {
            _events.Add(new SimEvent("meet_ambush", near, 0, 0) { Detail = rival.Name });
            MeetFight(rival, near, playerAttacks: false);
            return;
        }
        if (choice == "info") _events.Add(new SimEvent("meet_spied", near, spied, 0) { Detail = rival.Name });
        PendingMeet = new RivalMeet(rival.Id, rival.Name, near, Power, them.Power, win, Math.Max(0, Capacity - CargoCount),
            them.CargoCount, them.Animals, them.Wagons, choice, spied);
        if (AutoResolve) ResolveMeet("pass"); // offline: no choice made lets it pass
    }

    /// <summary>The player's answer to a meeting: "rob" (fight; the winner takes the loser's goods), "info" (learn the
    /// prices the rival saw, with the day it saw them) or anything else to let it pass.</summary>
    public bool ResolveMeet(string choice)
    {
        if (PendingMeet is not { } meet) return false;
        PendingMeet = null;
        if (_rivals.FirstOrDefault(r => r.Id == meet.RivalId) is not { Bankrupt: false } rival) return true;
        switch (choice)
        {
            case "rob":
                MeetFight(rival, meet.Near, playerAttacks: true);
                break;
            case "info":
                var learned = LearnFrom(rival.Sim);
                _events.Add(new SimEvent("meet_info", meet.Near, learned, 0) { Detail = rival.Name });
                rival.Books.Note(rival.Sim.Day, "spied", meet.Near, "player", learned, 0, rival.Sim.Cash);
                break;
            default:
                _events.Add(new SimEvent("meet_pass", meet.Near, 0, 0) { Detail = rival.Name });
                break;
        }
        return true;
    }

    /// <summary>Win chance = power / (power + rival's power), as against monsters. The winner takes the loser's goods,
    /// the loser loses a day like a lost monster fight.</summary>
    private void MeetFight(RivalCompany rival, string near, bool playerAttacks)
    {
        var them = rival.Sim;
        var playerWins = NextRandom() < Power / (Power + them.Power);
        var (winner, loser) = playerWins ? (this, them) : (them, this);
        var units = winner.TakeLoot(loser, Rules.RivalMeet!.RobShare);
        loser._stallDays += Rules.Encounters.LoseDelayDays;
        loser.UpdateTravelDaysLeft();
        winner.UpdateTravelDaysLeft();
        _events.Add(new SimEvent(playerWins ? "meet_won" : "meet_lost", near, units, playerAttacks ? 1 : 0) { Detail = rival.Name });
        rival.Books.Note(them.Day, playerWins ? "rob_lost" : "rob_won", near, playerAttacks ? "player" : "rival", units, 0, them.Cash);
    }

    /// <summary>The winner takes the loser's dearest goods (by base price, older lots first): at most
    /// <paramref name="share"/> of the loser's cargo and only as many as it has room for (drafts). The goods cost the
    /// winner nothing; what does not fit stays with the loser.</summary>
    private int TakeLoot(Simulation loser, double share)
    {
        var picks = LootPicks(loser, this, share);
        if (picks.Count == 0) return 0;
        foreach (var i in picks)
        {
            var lot = loser._cargo[i];
            _cargo.Add(new Lot(lot.Good, lot.Origin, lot.Day, 0m));
        }
        var taken = new HashSet<int>(picks);
        var kept = loser._cargo.Where((_, i) => !taken.Contains(i)).ToList();
        loser._cargo.Clear();
        loser._cargo.AddRange(kept);
        return picks.Count;
    }

    /// <summary>Positions in the loser's cargo of the goods the winner would take.</summary>
    internal static List<int> LootPicks(Simulation loser, Simulation winner, double share)
    {
        var count = Math.Min(Math.Max(0, winner.Capacity - winner.CargoCount), (int)Math.Floor(loser._cargo.Count * share));
        if (count <= 0) return new();
        var goods = loser.Rules.Goods;
        return Enumerable.Range(0, loser._cargo.Count)
            .OrderByDescending(i => goods[loser._cargo[i].Good].Base)
            .ThenBy(i => loser._cargo[i].Day)
            .ThenBy(i => i)
            .Take(count).ToList();
    }

    /// <summary>What the goods that would change hands are worth, by the judge's own reckoning.</summary>
    internal static double LootValue(Simulation loser, Simulation winner, double share, Func<string, double> value) =>
        LootPicks(loser, winner, share).Sum(i => value(loser._cargo[i].Good));

    /// <summary>Takes the other caravan's price news: every city it saw more recently than this caravan, with the day it
    /// saw it (user decision 2026-12-10). Returns how many cities were new.</summary>
    private int LearnFrom(Simulation other)
    {
        var learned = 0;
        foreach (var (city, seen) in other._memory)
            if (!_memory.TryGetValue(city, out var mine) || seen.Day > mine.Day)
            {
                _memory[city] = seen;
                learned++;
            }
        return learned;
    }

    /// <summary>How many cities the other caravan saw more recently than this one.</summary>
    internal int NewsFrom(Simulation other) =>
        other._memory.Count(m => !_memory.TryGetValue(m.Key, out var mine) || m.Value.Day > mine.Day);

    /// <summary>Days until the caravans of the pending meeting are out of reach at their speeds now
    /// (infinity while they keep pace).</summary>
    public double MeetDaysLeft
    {
        get
        {
            if (PendingMeet is not { } meet || Spot is not { } a ||
                _rivals.FirstOrDefault(r => r.Id == meet.RivalId)?.Sim is not { } them || them.Spot is not { } b || a.Road != b.Road)
                return 0;
            var range = Rules.RivalMeet!.ContactKm;
            var gap = a.Along - b.Along;
            var v = Velocity - them.Velocity;
            if (Math.Abs(v) < 1e-9) return double.PositiveInfinity;
            return Math.Max(0, (v > 0 ? range - gap : gap + range) / Math.Abs(v));
        }
    }

    /// <summary>Debug and UI tests: put a rival on this caravan's road <paramref name="km"/> ahead, coming the other way.</summary>
    public bool DebugRivalAhead(int index, double km)
    {
        if (Spot is not { } me || index < 0 || index >= _rivals.Count || _rivals[index].Bankrupt) return false;
        var rival = _rivals[index].Sim;
        var start = Math.Clamp(me.RoadKm - (me.Km + km), 0, me.RoadKm);
        rival.CityId = me.B;
        rival.SetPlan(new TravelPlan(new[] { new TravelLeg(new Route(me.B, me.A, me.RoadKm), start) }));
        rival._timeDays = _timeDays;
        var id = _rivals[index].Id;
        _meetGaps.Remove(id);
        _meetContacts.Remove(id);
        if (PendingMeet?.RivalId == id) PendingMeet = null;
        return true;
    }

    /// <summary>Tests: a party of this many horses of one breed.</summary>
    internal void DebugHorses(int count, string breed = "normal")
    {
        _horses.Clear();
        for (var i = 0; i < count; i++) _horses.Add(breed);
        UpdateTravelDaysLeft();
    }
}
