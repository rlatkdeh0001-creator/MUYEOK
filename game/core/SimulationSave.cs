using System.Text.Json;
using System.Text.Json.Serialization;

namespace Muyeok.Core;

/// <summary>Save data for offline progress. Plain records so System.Text.Json can round-trip them.</summary>
public sealed record SaveLot(string Good, string Origin, int Day, decimal Cost, decimal Tax = 0, bool LossOk = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SaveBatch? Batch = null);
public sealed record SaveBatch(int Units, decimal Low, decimal High, int LastDay);
public readonly record struct RumorKey(string Kind, string Place, string Subject);
public sealed record SaveLeg(string A, string B, double Km, double StartOffset,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Tier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Returning = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool DirectionUnknown = false);
/// <summary>A rival company: its caravan state (the market and stables are shared and saved with the player).</summary>
public sealed record RivalSave(string Id, SaveData State, ulong Rng, RivalMind? Mind = null, LedgerSave? Books = null);
/// <summary>The rival brain's memory between trips.</summary>
public sealed record RivalMind(decimal TripStartCash, int TripStartDay, bool LastTripFull, double ProfitPerDay, string? TripFrom = null);
public sealed record SaveData(int Version, string CityId, int Day, double TimeDays, decimal Cash, ulong Rng,
    List<SaveLot> Cargo, List<string> Horses, int Wagons, int FoodPortion, bool Hungry, int HungerDebt,
    int NegativeDays, int PositiveStreak, bool Bankrupt, int StallDays, Encounter? Pending,
    List<SaveLeg>? Legs, double JourneyPos, int LegIndex, double LegEndOffset,
    Dictionary<string, double> SkillXp, Dictionary<string, double> Invest, Dictionary<string, double> FoodGauge,
    Dictionary<string, MarketMemory> Memory, Dictionary<string, double> MarketStock, Dictionary<string, int[]> Stables,
    Dictionary<string, double>? Fulfillment = null, ulong? MarketRng = null, int RumorDay = -1, string? RumorCity = null, int RumorIndex = 0,
    List<RivalSave>? Rivals = null, bool Victory = false,
    RivalMeet? Meet = null, List<string>? MeetContacts = null, Dictionary<string, double>? MeetGaps = null,
    TradePolicy? Policy = null, Dictionary<string, int>? Potions = null, AutoTradeSave? AutoTrade = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WarRecord[]? Wars = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoadLink[]? RoadTiers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RoadProgressSave? RoadProgress = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RumorKey[]? HeardRumors = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkshopSupplySave[]? WorkshopSupply = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RealmFoodSave[]? RealmFood = null);

public sealed partial class Simulation
{
    public string Save() => JsonSerializer.Serialize(BuildSave(shared: false));

    /// <summary>shared = a rival's caravan only (no market, stables or rivals).</summary>
    private SaveData BuildSave(bool shared)
    {
        // Keep the old JSON only if its cursor would still recover the same topics on reload.
        var heard = _heardRumors;
        if (heard is not null && LegacyRumorTopics() is { } legacy && heard.SetEquals(legacy)) heard = null;

        return new(Rules.SaveVersion, CityId, Day, _timeDays, Cash, _rng,
        SaveCargo(), _horses.ToList(), Wagons,
        _foodPortion, Hungry, HungerDebt, NegativeDays, _positiveStreak, Bankrupt, _stallDays, PendingEncounter,
        ActiveJourney?.Legs.Select(l => new SaveLeg(l.A, l.B, l.Road.Km, l.StartOffset,
            Rules.Travel.Links is null ? null : l.Road.Tier, l.Returning, l.DirectionUnknown)).ToList(),
        _journeyPos, _legIndex, _legEndOffset, new(SkillXp), new(Invest), new(FoodGauge),
        new(_memory), shared ? new() : Market.ExportStock(), shared ? new() : Stables.Export(),
        shared ? null : Market.ExportFulfillment(), shared ? null : Market.RngState,
        _rumorDay, _rumorCity, heard?.Count ?? _rumorIndex,
        shared ? null : _rivals.Select(r => new RivalSave(r.Id, r.Sim.BuildSave(shared: true), r.RngState, r.Mind, r.BooksSave)).ToList(),
        Victory, PendingMeet, shared ? null : _meetContacts.OrderBy(x => x, StringComparer.Ordinal).ToList(),
        shared ? null : new(_meetGaps),
        // The 상행 원칙 and the potions are the player's own (P2d-1): a rival's caravan saves neither.
        shared ? null : Policy,
        shared || _potions.Count == 0 ? null : _potions.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value),
        shared ? null : SaveAutoTrade(), shared ? null : Market.ExportWars(), shared ? null : Market.Roads.Export(),
        shared ? null : Market.Roads.Progress?.Export(),
        heard?.OrderBy(k => k.Kind, StringComparer.Ordinal).ThenBy(k => k.Place, StringComparer.Ordinal)
            .ThenBy(k => k.Subject, StringComparer.Ordinal).ToArray(),
        shared ? null : Market.ExportWorkshopSupply(), shared ? null : Market.ExportRealmFood());
    }

    // Version check precedes deserialization: an old cargo/road schema may not even be readable today.
    // Without a world, identify either supported schema. The bridge and Load always require a specific world.
    public static bool IsCurrentSave(string json, int? expectedVersion = null)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(SaveData.Version), out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var n) ||
            (expectedVersion.HasValue && n != expectedVersion.Value)) return false;
        var hasTiers = root.TryGetProperty(nameof(SaveData.RoadTiers), out var tiers);
        return n == 3 && !hasTiers || n == 4 && hasTiers && tiers.ValueKind == JsonValueKind.Array;
    }

    public static Simulation Load(Balance rules, string json)
    {
        var s = JsonSerializer.Deserialize<SaveData>(json) ?? throw new InvalidDataException("Empty save");
        if (s.Version != rules.SaveVersion) throw new InvalidDataException($"Unsupported save version {s.Version} for this world");
        var sim = new Simulation(rules, s.CityId);
        sim.Market.Roads.Restore(s.RoadTiers);
        // Earlier v4 worlds carry tiers but no logistics. Their first day under R2 starts at zero.
        if (s.RoadProgress != null)
        {
            var progress = sim.Market.Roads.Progress ?? throw new InvalidDataException("Unexpected road progress");
            progress.Restore(s.RoadProgress);
        }
        // Only the root can distinguish pre-R2 saves: rival states always omit road progress.
        var legacyTurns = s.Version == 4 && s.RoadProgress is null && sim.Market.Roads.Progress != null;
        sim.Apply(s, shared: false, legacyTurns);
        foreach (var saved in s.Rivals ?? new List<RivalSave>())
            if (sim._rivals.FirstOrDefault(r => r.Id == saved.Id) is { } rival)
            {
                rival.Sim.Apply(saved.State, shared: true, legacyTurns);
                rival.RngState = saved.Rng;
                if (saved.Mind is { } mind) rival.Mind = mind;
                if (saved.Books is { } books) rival.BooksSave = books;
            }
        return sim;
    }

    private TravelLeg RestoreLeg(SaveLeg leg, bool inferReturn)
    {
        if (Rules.Travel.Links is null) return new TravelLeg(new Route(leg.A, leg.B, leg.Km), leg.StartOffset);
        if (leg is not { A: string origin, B: string destination } || !Rules.Cities.ContainsKey(origin))
            throw new InvalidDataException("Saved road leg has an unknown endpoint");
        var road = _routes.Direct(origin).FirstOrDefault(r => r.B == destination);
        if (road is null || road.Km != leg.Km || road.Tier != leg.Tier || leg.StartOffset < 0 || leg.StartOffset > road.Km)
            throw new InvalidDataException($"Saved leg does not match the road network: {leg.A}–{leg.B}");
        if (!inferReturn || leg.StartOffset == 0)
            return new TravelLeg(road, leg.StartOffset, leg.Returning, leg.DirectionUnknown);

        // R1 kept CityId at the trip's departure but remembered every waypoint.
        // Only a single remembered endpoint identifies the last stop on this leg.
        var originKnown = _memory.ContainsKey(origin);
        var destinationKnown = _memory.ContainsKey(destination);
        if (originKnown == destinationKnown)
            return new TravelLeg(road, leg.StartOffset, DirectionUnknown: true);
        return new TravelLeg(road, leg.StartOffset, Returning: destinationKnown);
    }

    private void Apply(SaveData s, bool shared, bool legacyTurns)
    {
        if (s.Version != Rules.SaveVersion || shared && (s.RoadTiers != null || s.RoadProgress != null ||
            s.WorkshopSupply != null || s.RealmFood != null))
            throw new InvalidDataException("Incompatible caravan save");
        CityId = s.CityId;
        Day = s.Day; Cash = s.Cash; Wagons = s.Wagons; Hungry = s.Hungry; HungerDebt = s.HungerDebt;
        NegativeDays = s.NegativeDays; Bankrupt = s.Bankrupt; PendingEncounter = s.Pending;
        Victory = s.Victory;
        PendingMeet = s.Meet;
        _meetContacts.Clear();
        foreach (var id in s.MeetContacts ?? new()) _meetContacts.Add(id);
        _meetGaps.Clear();
        foreach (var (id, gap) in s.MeetGaps ?? new()) _meetGaps[id] = gap;
        _timeDays = s.TimeDays;
        _rng = s.Rng;
        _horses.Clear();
        _horses.AddRange(s.Horses);
        RecountHorses();
        RestoreCargo(s.Cargo);
        _foodPortion = s.FoodPortion;
        _positiveStreak = s.PositiveStreak;
        _stallDays = s.StallDays;
        foreach (var (k, v) in s.SkillXp) SkillXp[k] = v;
        foreach (var (k, v) in s.Invest) Invest[k] = v;
        foreach (var (k, v) in s.FoodGauge) FoodGauge[k] = v;
        _memory.Clear();
        foreach (var (k, v) in s.Memory) _memory[k] = v;
        if (!shared)
        {
            // A save from before P2d-1 has neither: the start policy and no potions.
            Policy = s.Policy ?? Rules.PolicyRules?.Start ?? BeforePolicy;
            _potions.Clear();
            foreach (var (k, v) in s.Potions ?? new()) if (v > 0) _potions[k] = v;
            Market.ImportStock(s.MarketStock);
            Market.RestoreWorkshopSupply(s.WorkshopSupply, s.Day);
            Market.ImportWars(s.Wars, s.MarketStock, legacySurvey: s.RoadProgress is null);
            Market.RestoreRealmFood(s.RealmFood);
            Market.ImportFulfillment(s.Fulfillment);
            if (s.MarketRng is { } mr) Market.RngState = mr;
            Stables.Import(s.Stables);
        }
        _rumorDay = s.RumorDay; _rumorCity = s.RumorCity ?? "";
        _heardRumors = UsesRumorTopics ? s.HeardRumors?.ToHashSet() : null;
        _rumorIndex = _heardRumors is null ? s.RumorIndex : 0;
        // Resolve the old cursor before a road opens or a delivery inserts a rally at the last inn.
        if (UsesRumorTopics) _heardRumors ??= LegacyRumorTopics()?.ToHashSet();
        ActiveJourney = s.Legs is { Count: > 0 } legs
            ? new TravelPlan(legs.Select((leg, i) => RestoreLeg(leg, legacyTurns && i == s.LegIndex)).ToArray())
            : null;
        _journeyPos = s.JourneyPos;
        _legIndex = s.LegIndex;
        _legEndOffset = s.LegEndOffset;
        UpdateTravelDaysLeft();
        if (!shared) LoadAutoTrade(s.AutoTrade);
    }
}