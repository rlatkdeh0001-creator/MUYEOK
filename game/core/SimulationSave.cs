using System.Text.Json;
using System.Text.Json.Serialization;

namespace Muyeok.Core;

/// <summary>Save data for offline progress. Plain records so System.Text.Json can round-trip them.</summary>
public sealed record SaveLot(string Good, string Origin, int Day, decimal Cost, decimal Tax = 0, bool LossOk = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SaveBatch? Batch = null);
public sealed record SaveBatch(int Units, decimal Low, decimal High, int LastDay);
public sealed record SaveLeg(string A, string B, int Km, double StartOffset);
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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WarRecord[]? Wars = null);

public sealed partial class Simulation
{
    private const int SaveVersion = 3; // Expansion 1 changes city IDs, goods, and production stocks.

    public string Save() => JsonSerializer.Serialize(BuildSave(shared: false));

    /// <summary>shared = a rival's caravan only (no market, stables or rivals).</summary>
    private SaveData BuildSave(bool shared) => new(SaveVersion, CityId, Day, _timeDays, Cash, _rng,
        _cargo.Select(SaveCargoLot).ToList(), _horses.ToList(), Wagons,
        _foodPortion, Hungry, HungerDebt, NegativeDays, _positiveStreak, Bankrupt, _stallDays, PendingEncounter,
        ActiveJourney?.Legs.Select(l => new SaveLeg(l.A, l.B, l.Road.Km, l.StartOffset)).ToList(),
        _journeyPos, _legIndex, _legEndOffset, new(SkillXp), new(Invest), new(FoodGauge),
        new(_memory), shared ? new() : Market.ExportStock(), shared ? new() : Stables.Export(),
        shared ? null : Market.ExportFulfillment(), shared ? null : Market.RngState,
        _rumorDay, _rumorCity, _rumorIndex,
        shared ? null : _rivals.Select(r => new RivalSave(r.Id, r.Sim.BuildSave(shared: true), r.RngState, r.Mind, r.BooksSave)).ToList(),
        Victory, PendingMeet, shared ? null : _meetContacts.OrderBy(x => x, StringComparer.Ordinal).ToList(),
        shared ? null : new(_meetGaps),
        // The 상행 원칙 and the potions are the player's own (P2d-1): a rival's caravan saves neither.
        shared ? null : Policy,
        shared || _potions.Count == 0 ? null : _potions.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value),
        shared ? null : SaveAutoTrade(), shared ? null : Market.ExportWars());

    // Version check precedes deserialization: an old cargo/road schema may not even be readable today.
    public static bool IsCurrentSave(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty(nameof(SaveData.Version), out var version) && version.TryGetInt32(out var n) && n == SaveVersion;
    }

    public static Simulation Load(Balance rules, string json)
    {
        var s = JsonSerializer.Deserialize<SaveData>(json) ?? throw new InvalidDataException("Empty save");
        if (s.Version != SaveVersion) throw new InvalidDataException($"Unsupported save version {s.Version}; expansion 1 requires a new game");
        var sim = new Simulation(rules, s.CityId);
        sim.Apply(s, shared: false);
        foreach (var saved in s.Rivals ?? new List<RivalSave>())
            if (sim._rivals.FirstOrDefault(r => r.Id == saved.Id) is { } rival)
            {
                rival.Sim.Apply(saved.State, shared: true);
                rival.RngState = saved.Rng;
                if (saved.Mind is { } mind) rival.Mind = mind;
                if (saved.Books is { } books) rival.BooksSave = books;
            }
        return sim;
    }

    private void Apply(SaveData s, bool shared)
    {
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
            Market.ImportWars(s.Wars, s.MarketStock);
            Market.ImportFulfillment(s.Fulfillment);
            if (s.MarketRng is { } mr) Market.RngState = mr;
            Stables.Import(s.Stables);
        }
        _rumorDay = s.RumorDay; _rumorCity = s.RumorCity ?? ""; _rumorIndex = s.RumorIndex;
        ActiveJourney = s.Legs is { Count: > 0 } legs
            ? new TravelPlan(legs.Select(l => new TravelLeg(new Route(l.A, l.B, l.Km), l.StartOffset)).ToArray())
            : null;
        _journeyPos = s.JourneyPos;
        _legIndex = s.LegIndex;
        _legEndOffset = s.LegEndOffset;
        UpdateTravelDaysLeft();
        if (!shared) LoadAutoTrade(s.AutoTrade);
    }
}
