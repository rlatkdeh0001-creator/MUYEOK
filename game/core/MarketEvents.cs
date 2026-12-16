namespace Muyeok.Core;

/// <summary>An event in progress. Total 0 = open-ended (war lasts while a city of the country is a war front).</summary>
public sealed record ActiveEvent(int Left, int Total)
{
    /// <summary>0 = just started, 1 = in full swing, 2 = winding down (rumours: 시작됐대요 / 한창이래요 / 끝나간대요).</summary>
    public int Stage => Total <= 0 ? 1 : (Total - Left) * 3 < Total ? 0 : Left * 3 <= Total ? 2 : 1;
}

/// <summary>
/// National events (user decisions 2026-12-04):
/// - An event hits a whole country (realm), never one town and never the whole world.
/// - Harvests are decided once a year at harvest time: normally famine 10% / bumper 10%; the year after a war famine 50%;
///   the year after a famine bumper 50%.
/// - Events move stocks, not prices: the stock is pulled toward the level where the price is the event multiplier × usual
///   (about 15 days in), then NPC trade brings it back (1–2 months on average, as fast as 15 days; random per event).
///   Goods the player brings in therefore lower the price at once.
/// - Events are not written to the company log; players hear them at the inn or see them on the spot.
/// </summary>
public sealed partial class Market
{
    private readonly Dictionary<(string Realm, string Event), ActiveEvent> _active = new();
    private readonly Dictionary<(string Realm, string Event), (int Days, int Duration)> _pending = new();
    private readonly List<(string Realm, string Event)> _startedToday = new();
    private readonly Dictionary<string, int> _lastWarDay = new();
    private readonly Dictionary<string, int> _famineEndDay = new();
    private readonly Dictionary<string, string> _lastHarvest = new();
    private readonly List<(int Day, string Realm, string Event)> _history = new();
    private int _day;

    private const string Famine = "harvest_failure";
    private int Year => _balance.Time.GameDaysPerMonth * 12;
    private EventRules? EventData => _rules.Events;

    /// <summary>Days since the game started (day 0 = 1 January of year 1).</summary>
    public int Day => _day;
    public int DayOfYear => _day % Year;
    public IReadOnlyDictionary<(string Realm, string Event), ActiveEvent> ActiveEvents => _active;
    public IReadOnlyDictionary<(string Realm, string Event), (int Days, int Duration)> PendingEvents => _pending;
    /// <summary>Events that started on the last AdvanceDay.</summary>
    public IReadOnlyList<(string Realm, string Event)> StartedToday => _startedToday;
    /// <summary>Every event start since the market was created (not saved; for tests and debugging).</summary>
    public IReadOnlyList<(int Day, string Realm, string Event)> History => _history;
    public string LastHarvest(string realm) => _lastHarvest.GetValueOrDefault(realm, "normal");
    private string[] _realms = [];
    private readonly Dictionary<string, string[]> _neighbors = new();
    private readonly List<(string Realm, string Event)> _rollKeys = new();
    private KeyValuePair<string, NationalEvent>[] _wars = [], _postwar = [], _afterWar = [], _rolls = [];
    private readonly Dictionary<string, List<NationalEvent>> _byRealm = new();
    private bool _changed;
    public IEnumerable<string> RealmIds => _realms;

    private void InitEventTables()
    {
        _realms = _balance.Cities.Values.Select(c => c.Realm).Distinct().Order(StringComparer.Ordinal).ToArray();
        if (EventData is not { } data) return;
        _wars = data.Events.Where(x => x.Value.Roll == "war").ToArray();
        _postwar = data.Events.Where(x => x.Value.Roll == "postwar").ToArray();
        _afterWar = data.Events.Where(x => x.Value.ChanceIf?.ContainsKey("after_war") == true).ToArray();
        _rolls = data.Events.OrderBy(x => x.Key, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Countries joined to this one by a road.</summary>
    public IEnumerable<string> NeighborRealms(string realm) => _builtRoads
        .Select(r => (A: _balance.Cities[r.A].Realm, B: _balance.Cities[r.B].Realm))
        .Where(p => p.A != p.B && (p.A == realm || p.B == realm)).Select(p => p.A == realm ? p.B : p.A).Distinct();

    // ── effects on other systems ───────────────────────────────────────────
    private readonly record struct Effects(double Flow, double Tariff, double Encounter, double Speed);
    private readonly Dictionary<string, Effects> _effects = new();
    private Effects EffectsFor(string realm) => _effects.GetValueOrDefault(realm, new Effects(1, 1, 1, 1));

    private void RefreshEffects(string realm)
    {
        _changed = true;
        Array.Fill(_cityRates, double.NaN);
        _effects.Remove(realm);
        if (EventData is not { } data) return;
        var m = new Effects(1, 1, 1, 1);
        foreach (var (country, id) in _active.Keys)
        {
            if (country != realm) continue;
            var e = data.Events[id];
            m = new(m.Flow * e.FlowMult, m.Tariff * e.TariffMult, m.Encounter * e.EncounterMult, m.Speed * e.SpeedMult);
        }
        _effects[realm] = m;
    }

    private double EventFlowMult(string realm) => EffectsFor(realm).Flow;
    public double TariffMult(string realm) => EffectsFor(realm).Tariff;
    /// <summary>Encounter chance multiplier on a road (the stronger of the two countries it joins).</summary>
    public double EncounterMult(string a, string b) =>
        Math.Max(EffectsFor(_balance.Cities[a].Realm).Encounter, EffectsFor(_balance.Cities[b].Realm).Encounter);
    /// <summary>Travel speed multiplier on a road (the slower of the two countries).</summary>
    public double SpeedMult(string a, string b) =>
        Math.Min(EffectsFor(_balance.Cities[a].Realm).Speed, EffectsFor(_balance.Cities[b].Realm).Speed);

    // ── control ────────────────────────────────────────────────────────────
    /// <summary>Starts an event now (debug and tests).</summary>
    public void StartEvent(string realm, string id, int days)
    {
        if (id == "tension") throw new ArgumentException("Tension requires a pair", nameof(id));
        if (EventData?.Events.ContainsKey(id) != true) throw new ArgumentException("Unknown event", nameof(id));
        Begin(realm, id, days);
        UpdateEventMults();
    }

    /// <summary>Ends an event now (debug and tests); recovery starts as usual.</summary>
    public void EndEvent(string realm, string id)
    {
        if (id == "tension") return; // The W1 pair owns both clocks, including in the debug event panel.
        if (_active.ContainsKey((realm, id))) Finish(realm, id);
        UpdateEventMults();
    }

    private void Begin(string realm, string id, int days)
    {
        _active[(realm, id)] = new ActiveEvent(days, days);
        RefreshEffects(realm);
        _startedToday.Add((realm, id));
        _history.Add((_day, realm, id));
    }

    private void RemoveEvent<T>(Dictionary<(string Realm, string Event), T> events, (string Realm, string Event) key)
    {
        events.Remove(key);
        // Saves preserve the surviving order but not free slots. Append new W2 events in the
        // same order after reload: this also determines recovery draws and price multipliers.
        if (_balance.WarCycle is { Auto: true }) Compact(events);
    }

    private void Finish(string realm, string id)
    {
        RemoveEvent(_active, (realm, id));
        RefreshEffects(realm);
        if (id == Famine) _famineEndDay[realm] = _day;
        var e = EventData!.Events[id];
        var range = EventData.RecoveryRateMult;
        var mult = range[0] + NextRandom() * (range[1] - range[0]);   // one recovery speed per event
        foreach (var s in AllPiles().Where(s => s.Realm == realm && e.Mult(s.Class, s.Good, s.Producer) != 1))
        {
            s.RecoverMult = mult;
            s.RecoverDays = EventData.RecoveryDays;
        }
    }

    private int Duration(NationalEvent e) => e.MinDays + (int)(NextRandom() * (e.MaxDays - e.MinDays + 1));
    private IEnumerable<Stockpile> AllPiles() => _producers.Values.Concat(_pools.Values).Concat(_side.Values).Concat(_inputs.Values);

    private bool AtWar(string realm)
    {
        foreach (var (city, state) in _warState)
            if (state == "war_front" && _balance.Cities[city].Realm == realm) return true;
        return false;
    }

    private bool NeighborHas(string realm, string id)
    {
        foreach (var n in _neighbors[realm]) if (_active.ContainsKey((n, id))) return true;
        return false;
    }

    private void RollEvents()
    {
        _startedToday.Clear();
        if (EventData is not { } data) return;
        _day++;
        var doy = DayOfYear;
        // 1. running events and announced ones
        _rollKeys.Clear();
        _rollKeys.AddRange(_active.Keys);
        foreach (var key in _rollKeys)
        {
            var a = _active[key];
            if (a.Total <= 0) continue;
            if (a.Left <= 1) Finish(key.Realm, key.Event);
            else _active[key] = a with { Left = a.Left - 1 };
        }
        _rollKeys.Clear();
        _rollKeys.AddRange(_pending.Keys);
        foreach (var key in _rollKeys)
        {
            var (days, duration) = _pending[key];
            if (days <= 1) { RemoveEvent(_pending, key); Begin(key.Realm, key.Event, duration); }
            else _pending[key] = (days - 1, duration);
        }
        foreach (var realm in _realms)
        {
            // 2. war follows the war fronts; when it ends: postwar rebuilding, and bandits are likely
            var atWar = AtWar(realm);
            if (atWar) _lastWarDay[realm] = _day;
            foreach (var (id, e) in _wars)
            {
                if (atWar && !_active.ContainsKey((realm, id))) Begin(realm, id, 0);
                else if (!atWar && _active.ContainsKey((realm, id)))
                {
                    Finish(realm, id);
                    foreach (var (pid, pe) in _postwar) Begin(realm, pid, Duration(pe));
                    foreach (var (bid, be) in _afterWar)
                        if (!_active.ContainsKey((realm, bid)) && NextRandom() < be.ChanceIf!["after_war"]) Begin(realm, bid, Duration(be));
                }
            }
            // 3. harvest, once a year
            if (doy == data.Harvest.DayOfYear)
            {
                var afterWar = _lastWarDay.TryGetValue(realm, out var w) && _day - w <= Year;
                var table = afterWar ? data.Harvest.AfterWar : LastHarvest(realm) == Famine ? data.Harvest.AfterFamine : data.Harvest.Normal;
                var roll = NextRandom();
                var outcome = "normal";
                foreach (var (id, chance) in table.OrderBy(x => x.Key, StringComparer.Ordinal))
                {
                    if (roll < chance) { outcome = id; break; }
                    roll -= chance;
                }
                _lastHarvest[realm] = outcome;
                if (data.Events.TryGetValue(outcome, out var he) && !_active.ContainsKey((realm, outcome))) Begin(realm, outcome, Duration(he));
            }
            // 4. seasonal (cold winter, heat wave) on their day; 5. the rest by daily chance
            foreach (var (id, e) in _rolls)
            {
                if (_active.ContainsKey((realm, id)) || _pending.ContainsKey((realm, id))) continue;
                if (e.Roll == "season" && e.RollDay == doy)
                {
                    if (NextRandom() < e.Chance(realm)) Begin(realm, id, Duration(e));
                }
                else if (e.Roll == "daily")
                {
                    var chance = e.Chance(realm);
                    if (e.ChanceIf is { } cond)
                    {
                        if (cond.TryGetValue("famine", out var cf) && (_active.ContainsKey((realm, Famine)) ||
                            (_famineEndDay.TryGetValue(realm, out var fe) && _day - fe <= data.FamineMemoryDays))) chance = Math.Max(chance, cf);
                        if (cond.TryGetValue("at_war", out var cw) && atWar) chance = Math.Max(chance, cw);
                        if (cond.TryGetValue("neighbor_plague", out var cn) && NeighborHas(realm, id))
                            chance = Math.Max(chance, cn);
                    }
                    if (NextRandom() >= chance / Year) continue;
                    if (e.LeadDays is { Length: 2 } lead) _pending[(realm, id)] = (lead[0] + (int)(NextRandom() * (lead[1] - lead[0] + 1)), Duration(e));
                    else Begin(realm, id, Duration(e));
                }
            }
        }
        if (_changed) UpdateEventMults();
    }

    private void UpdateEventMults()
    {
        _changed = false;
        foreach (var group in _byRealm.Values) group.Clear();
        if (EventData is { } ev)
            foreach (var (realm, id) in _active.Keys)
            {
                if (!_byRealm.TryGetValue(realm, out var group)) _byRealm[realm] = group = new();
                group.Add(ev.Events[id]);
            }
        foreach (var s in _dailyPiles ??= AllPiles().ToArray())
        {
            var m = 1.0;
            if (_byRealm.TryGetValue(s.Realm, out var group))
                foreach (var effect in group) m *= effect.Mult(s.Class, s.Good, s.Producer);
            s.EventMult = m;
        }
    }

    // ── save ───────────────────────────────────────────────────────────────
    private void ExportEvents(Dictionary<string, double> d)
    {
        d["D|day"] = _day;
        foreach (var ((realm, id), a) in _active) { d[$"E|{realm}|{id}"] = a.Left; d[$"ET|{realm}|{id}"] = a.Total; }
        foreach (var ((realm, id), p) in _pending) { d[$"Q|{realm}|{id}"] = p.Days; d[$"QD|{realm}|{id}"] = p.Duration; }
        foreach (var (realm, day) in _lastWarDay) d[$"LW|{realm}"] = day;
        foreach (var (realm, day) in _famineEndDay) d[$"FE|{realm}"] = day;
        foreach (var (realm, h) in _lastHarvest) d[$"LH|{realm}|{h}"] = 1;
    }

    private void ResetEvents()
    {
        _active.Clear(); _pending.Clear(); _lastWarDay.Clear(); _famineEndDay.Clear(); _lastHarvest.Clear();
        _effects.Clear();
        Array.Fill(_cityRates, double.NaN);
    }

    private bool ImportEvent(string key, double value)
    {
        var parts = key.Split('|');
        switch (parts[0])
        {
            case "D": _day = (int)value; return true;
            case "E": _active[(parts[1], parts[2])] = (_active.TryGetValue((parts[1], parts[2]), out var a) ? a : new ActiveEvent(0, 0)) with { Left = (int)value }; break;
            case "ET": _active[(parts[1], parts[2])] = (_active.TryGetValue((parts[1], parts[2]), out var t) ? t : new ActiveEvent(0, 0)) with { Total = (int)value }; break;
            case "Q": _pending[(parts[1], parts[2])] = ((int)value, _pending.GetValueOrDefault((parts[1], parts[2])).Duration); break;
            case "QD": _pending[(parts[1], parts[2])] = (_pending.GetValueOrDefault((parts[1], parts[2])).Days, (int)value); break;
            case "LW": _lastWarDay[parts[1]] = (int)value; return true;
            case "FE": _famineEndDay[parts[1]] = (int)value; return true;
            case "LH": _lastHarvest[parts[1]] = parts[2]; return true;
            default: return false;
        }
        if (parts[0] is "E" or "ET") RefreshEffects(parts[1]);
        return true;
    }
}
