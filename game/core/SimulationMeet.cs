namespace Muyeok.Core;

/// <summary>Where a caravan is on a road: the leg's cities in travel order and the km from the first one.</summary>
public readonly record struct RoadSpot(string A, string B, double Km, double RoadKm)
{
    private bool Forward => string.CompareOrdinal(A, B) <= 0;
    /// <summary>The road with its cities in a fixed order, so two caravans on one road can be compared.</summary>
    public string Road => Forward ? $"{A}|{B}" : $"{B}|{A}";
    /// <summary>Km from the first city of <see cref="Road"/>.</summary>
    public double Along => Forward ? Km : RoadKm - Km;
    /// <summary>+1 when moving away from the first city of <see cref="Road"/>, −1 when moving towards it.</summary>
    public int Heading => Forward ? 1 : -1;
}

/// <summary>A rival caravan met on the road, waiting for the player's choice (user decisions 2026-12-10).
/// <see cref="RivalChoice"/> is what the rival chose when they met: "share" (it offers to share price news) or "pass".
/// A rival that chose to rob has already fought, so no choice is left. <see cref="Stage"/> is "open", or "refused" after
/// the rival turned the player's offer to share down (then the player may fight for its news and goods, or let it pass).</summary>
public sealed record RivalMeet(string RivalId, string Name, string Near, double MyPower, double TheirPower, double WinChance,
    int MyRoom, int TheirCargo, int TheirAnimals, int TheirWagons, string RivalChoice, string Stage = "open");

/// <summary>
/// Meeting rival caravans on the road (user decisions 2026-12-10). Rival caravans travel the same roads at the same
/// moment as the player and are always shown on the map. When the player and a rival come within
/// <see cref="RivalMeetRules.ContactKm"/> on one road, they meet: the rival judges at once (rob by its level's rule, offer
/// to share price news, or let the player pass); unless it robbed, the player picks rob, share news or let it pass. An
/// offer to share can be refused; the one refused may then fight for the other's news and goods. Making no choice until
/// the two are out of reach again, or being offline, leaves it to the player's 상행 원칙 (user decision 2026-12-10; with the
/// start value "ignore" the rival is let pass). A fight is decided by power as against monsters: the winner takes
/// the loser's goods (and, after a refused offer, its news too), the loser loses a day. Robbing has no other price for
/// now (reputation comes later).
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

    private bool HasActiveRival()
    {
        foreach (var r in _rivals) if (!r.Bankrupt) return true;
        return false;
    }

    private bool WatchingRoads => _owner && Rules.RivalMeet is not null && ActiveJourney is not null && HasActiveRival();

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
            if (me is not { } a || them is not { } b || !((a.A == b.A && a.B == b.B) || (a.A == b.B && a.B == b.A)))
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

    /// <summary>The two are out of reach again (or one left the road): a choice not made is left to the 상행 원칙
    /// (user decision 2026-12-10, "원칙정한대로해").</summary>
    private void EndContact(RivalCompany rival)
    {
        _meetContacts.Remove(rival.Id);
        if (PendingMeet is { } meet && meet.RivalId == rival.Id) ResolveMeetByPolicy();
    }

    private void StartMeet(RivalCompany rival, RoadSpot me)
    {
        _meetContacts.Add(rival.Id);
        var them = rival.Sim;
        var near = me.Km <= me.RoadKm / 2.0 ? me.A : me.B;
        var win = Power / (Power + them.Power);
        _events.Add(new SimEvent("meet", near, 0, 0) { Detail = rival.Name });
        var choice = rival.JudgeMeet(this, 1 - win, Rules.RivalMeet!.RobShare);
        rival.Books.Note(them.Day, "meet", near, choice, 0, 0, them.Cash);
        if (choice == "rob")
        {
            _events.Add(new SimEvent("meet_ambush", near, 0, 0) { Detail = rival.Name });
            MeetFight(rival, near, playerAttacks: false, withNews: false);
            return;
        }
        if (choice == "share") _events.Add(new SimEvent("meet_offer", near, 0, 0) { Detail = rival.Name });
        PendingMeet = new RivalMeet(rival.Id, rival.Name, near, Power, them.Power, win, Math.Max(0, Capacity - CargoCount),
            them.CargoCount, them.Animals, them.Wagons, choice);
        if (AutoResolve) ResolveMeetByPolicy(); // offline: nobody chooses, so the 상행 원칙 does
    }

    /// <summary>
    /// Nobody answered the meeting (offline, or no button pressed before the two were out of reach): the player's 상행 원칙
    /// decides (user decision 2026-12-10, GROWTH.md 1.1). A button pressed on screen always came first, and a rival that
    /// chose to rob has already fought. ignore = let the rival pass, its offer unanswered; share_ok = take up its offer,
    /// or offer to share first (the rival judges by <see cref="RivalCompany.AcceptsShare"/>) and let it pass if refused
    /// (draft); attack = rob it when the win chance is at least fight_min_win (50%), otherwise let it pass (draft). After an
    /// offer the player made on screen was refused, attack fights for the rival's news and goods and the rest let it pass.
    /// </summary>
    internal void ResolveMeetByPolicy()
    {
        if (PendingMeet is not { } meet) return;
        switch (Policy.Rival)
        {
            case "attack" when meet.WinChance >= FightMinWin:
                _events.Add(new SimEvent("meet_policy", meet.Near, 0, (decimal)meet.WinChance) { Detail = meet.Name, Item = Policy.Rival });
                ResolveMeet(meet.Stage == "refused" ? "fight" : "rob");
                break;
            case "share_ok" when meet.Stage == "open":
                _events.Add(new SimEvent("meet_policy", meet.Near, meet.RivalChoice == "share" ? 1 : 0, (decimal)meet.WinChance)
                    { Detail = meet.Name, Item = Policy.Rival });
                ResolveMeet("share");
                if (PendingMeet is { Stage: "refused" }) ResolveMeet("pass"); // refused: let it pass
                break;
            default:
                LetPass(Policy.Rival);
                break;
        }
    }

    /// <summary>No choice: the rival is let pass (its offer, if any, stays unanswered). <paramref name="policy"/> is the
    /// 상행 원칙 value that let it pass.</summary>
    private void LetPass(string policy)
    {
        if (PendingMeet is not { } meet) return;
        PendingMeet = null;
        _events.Add(new SimEvent("meet_passed", meet.Near, 0, 0) { Detail = meet.Name, Item = policy });
    }

    /// <summary>The player's answer to a meeting (user decisions 2026-12-10): "rob" (fight; the winner takes the loser's
    /// goods), "share" (share price news; the rival may turn an offer down), "fight" (after a refused offer: fight for the
    /// rival's news and goods) or anything else to let it pass. Turning the rival's own offer down lets it judge again
    /// whether to take by force what it was refused.</summary>
    public bool ResolveMeet(string choice)
    {
        if (PendingMeet is not { } meet) return false;
        PendingMeet = null;
        if (_rivals.FirstOrDefault(r => r.Id == meet.RivalId) is not { Bankrupt: false } rival) return true;
        var near = meet.Near;
        if (meet.Stage == "refused")
        {
            if (choice is "fight" or "rob") MeetFight(rival, near, playerAttacks: true, withNews: true);
            else _events.Add(new SimEvent("meet_pass", near, 0, 0) { Detail = rival.Name });
            return true;
        }
        switch (choice)
        {
            case "rob":
                MeetFight(rival, near, playerAttacks: true, withNews: false);
                break;
            case "share" when meet.RivalChoice == "share" || rival.AcceptsShare(this):
                Share(rival, near);
                break;
            case "share":
                PendingMeet = meet with { Stage = "refused" };
                _events.Add(new SimEvent("meet_refused", near, 0, 0) { Detail = rival.Name });
                rival.Books.Note(rival.Sim.Day, "refused", near, "player", 0, 0, rival.Sim.Cash);
                break;
            default:
                if (meet.RivalChoice == "share")
                {
                    _events.Add(new SimEvent("meet_declined", near, 0, 0) { Detail = rival.Name });
                    rival.Books.Note(rival.Sim.Day, "declined", near, "player", 0, 0, rival.Sim.Cash);
                    if (rival.WouldRob(this, rival.Sim.Power / (Power + rival.Sim.Power), Rules.RivalMeet!.RobShare))
                    {
                        _events.Add(new SimEvent("meet_ambush", near, 0, 0) { Detail = rival.Name });
                        MeetFight(rival, near, playerAttacks: false, withNews: true);
                        break;
                    }
                }
                _events.Add(new SimEvent("meet_pass", near, 0, 0) { Detail = rival.Name });
                break;
        }
        return true;
    }

    /// <summary>Both caravans learn every city the other saw more recently, with the day it saw it.</summary>
    private void Share(RivalCompany rival, string near)
    {
        var learned = LearnFrom(rival.Sim);
        var taught = rival.Sim.LearnFrom(this);
        _events.Add(new SimEvent("meet_shared", near, learned, taught) { Detail = rival.Name });
        rival.Books.Note(rival.Sim.Day, "shared", near, "player", taught, 0, rival.Sim.Cash);
    }

    /// <summary>Win chance = power / (power + rival's power), as against monsters. The winner takes the loser's goods (and,
    /// in a fight over a refused offer, its price news); the loser loses a day like a lost monster fight.</summary>
    private void MeetFight(RivalCompany rival, string near, bool playerAttacks, bool withNews)
    {
        var them = rival.Sim;
        var playerWins = NextRandom() < Power / (Power + them.Power);
        var (winner, loser) = playerWins ? (this, them) : (them, this);
        var units = winner.TakeLoot(loser, Rules.RivalMeet!.RobShare);
        var news = withNews ? winner.LearnFrom(loser) : 0;
        loser._stallDays += Rules.Encounters.LoseDelayDays;
        loser.UpdateTravelDaysLeft();
        winner.UpdateTravelDaysLeft();
        _events.Add(new SimEvent(playerWins ? "meet_won" : "meet_lost", near, units, playerAttacks ? 1 : 0) { Detail = rival.Name });
        if (withNews) _events.Add(new SimEvent("meet_news", near, news, playerWins ? 1 : 0) { Detail = rival.Name });
        rival.Books.Note(them.Day, playerWins ? "rob_lost" : "rob_won", near, playerAttacks ? "player" : "rival", units, 0, them.Cash);
        if (withNews) rival.Books.Note(them.Day, playerWins ? "news_lost" : "news_won", near, "player", news, 0, them.Cash);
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
            AddUnit(new Lot(lot.Good, lot.Origin, lot.Day, 0m));
        }
        foreach (var group in picks.GroupBy(i => i).OrderByDescending(g => g.Key))
            loser.RemoveUnits(group.Key, group.Count());
        return picks.Count;
    }

    /// <summary>Positions in the loser's cargo of the goods the winner would take.</summary>
    internal static List<int> LootPicks(Simulation loser, Simulation winner, double share)
    {
        var count = Math.Min(Math.Max(0, winner.Capacity - winner.CargoCount), (int)Math.Floor(loser.CargoCount * share));
        if (count <= 0) return new();
        var goods = loser.Rules.Goods;
        return Enumerable.Range(0, loser._cargo.Count)
            .OrderByDescending(i => goods[loser._cargo[i].Good].Base)
            .ThenBy(i => loser._cargo[i].Day)
            .ThenBy(i => i)
            .SelectMany(i => Enumerable.Repeat(i, loser._cargo[i].Units))
            .Take(count).ToList();
    }

    /// <summary>Base price of the dearest good the winner would take.</summary>
    internal static double DearestBase(Simulation loser, List<int> picks) =>
        picks.Count == 0 ? 0 : loser.Rules.Goods[loser._cargo[picks[0]].Good].Base;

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
        rival.SetPlan(new TravelPlan(new[] { new TravelLeg(ActiveJourney!.Legs[_legIndex].Road.Reverse(), start) }));
        rival._timeDays = _timeDays;
        var id = _rivals[index].Id;
        _meetGaps.Remove(id);
        _meetContacts.Remove(id);
        if (PendingMeet?.RivalId == id) PendingMeet = null;
        return true;
    }

    /// <summary>Tests: carry goods picked up here at no cost.</summary>
    internal void DebugCargo(string good, int units)
    {
        for (var i = 0; i < units; i++) AddUnit(new Lot(good, CityId, Day, 0m));
    }

    /// <summary>Tests: see a city's prices today (as if passing through).</summary>
    internal void DebugRemember(string city) => Remember(city);

    /// <summary>Tests: a party of this many horses of one breed.</summary>
    internal void DebugHorses(int count, string breed = "normal")
    {
        _horses.Clear();
        for (var i = 0; i < count; i++) _horses.Add(breed);
        RecountHorses();
        UpdateTravelDaysLeft();
    }
}