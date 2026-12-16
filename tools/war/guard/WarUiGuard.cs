#if DEBUG
using Godot;
using Muyeok.Core;

// Copy into game/ only in the disposable render QA tree, never the shipping assembly.
public partial class EconomyBridge
{
    private const string InnCity = "kornfeld", OtherCity = "lamarche";
    private string HomeRealm => _rules.Cities[InnCity].Realm;
    private string OtherRealm => _rules.Cities[OtherCity].Realm;
    private int _rallyUnits;

    // Applies to the actual bridge instantiated by main.tscn, before _Ready. No save directory is needed.
    public EconomyBridge()
    {
        UseSave = false;
        UserRoot = ProjectSettings.GlobalizePath($"res://.godot/war-ui-{Guid.NewGuid():N}") + "/";
    }

    public bool WarUiIsolated() => !UseSave && Path.IsPathFullyQualified(UserRoot) && !Directory.Exists(UserRoot);

    public bool WarUiRally()
    {
        if (!WarUiIsolated() || _rules.WarCycle is not { Auto: false } cycle || cycle.RumorFillRatio != 0.7)
            return false;
        OpenWorld(_rules with { WarCycle = cycle with { Auto = true } });
        var market = _sim.Market;
        var threshold = market.RealmThreshold(HomeRealm);
        _rallyUnits = checked((int)Math.Ceiling(threshold * cycle.RumorFillRatio));
        if (_sim.CityId != InnCity || _rallyUnits <= 0 || _rallyUnits >= threshold) return false;
        market.DeliverFood(InnCity, _rallyUnits - 1);
        if (market.RallyRumor(HomeRealm)) return false;
        market.DeliverFood(InnCity, 1);
        EmitSignal(SignalName.Changed);
        return market.RallyRumor(HomeRealm) && market.WarBetween(HomeRealm, OtherRealm) is null;
    }

    public bool WarUiStartTension()
    {
        var market = _sim.Market;
        if (!WarUiIsolated() || !market.RallyRumor(HomeRealm)) return false;
        market.DeliverFood(InnCity, checked((int)Math.Ceiling(market.RealmThreshold(HomeRealm))) - _rallyUnits);
        market.DeliverFood(OtherCity, checked((int)Math.Ceiling(market.RealmThreshold(OtherRealm))));
        if (market.WarBetween(HomeRealm, OtherRealm) is not null) return false;
        WarUiAdvance(1);
        return market.WarBetween(HomeRealm, OtherRealm)?.Phase == WarPhase.Tension &&
            !market.RallyRumor(HomeRealm) && market.ActiveEvents.ContainsKey((OtherRealm, "tension"));
    }

    // Advance the real shared simulation clock, not just the market's date.
    private void WarUiAdvance(int days)
    {
        for (var i = 0; i < days; i++)
        {
            _sim.AdvanceDay();
            foreach (var ev in _sim.DrainEvents()) NoteEvent(ev);
        }
        EmitSignal(SignalName.Changed);
    }

    public bool WarUiAdvanceTension(bool oneDay)
    {
        if (!WarUiIsolated() || _sim.Market.WarBetween(HomeRealm, OtherRealm) is not { Phase: WarPhase.Tension } war)
            return false;
        var days = oneDay ? 1 : Math.Min(war.DaysLeft, (_rules.WarCycle!.TensionDays + 2) / 3);
        var before = _sim.Day;
        WarUiAdvance(days);
        return _sim.Day == before + days;
    }

    // Other legitimate events may precede the target. Every drink still has to be bought via the UI.
    public int WarUiDrinks(string kind, int stage)
    {
        var pool = _sim.RumorPool().ToList();
        if (pool.Count(r => r.Kind == kind) != 1 || pool.Any(r => r.Kind == "event" && r.Subject == "tension"))
            return 0;
        return pool.FindIndex(r => r.Kind == kind && (kind == "rally"
            ? r.Place == HomeRealm && r.Subject == ""
            : r.Stage == stage && ((r.Place == HomeRealm && r.Subject == OtherRealm) ||
                (r.Place == OtherRealm && r.Subject == HomeRealm)))) + 1;
    }
}
#endif
