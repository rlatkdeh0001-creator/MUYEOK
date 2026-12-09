using System.Text.Json;

namespace Muyeok.Core;

/// <summary>Save data for offline progress. Plain records so System.Text.Json can round-trip them.</summary>
public sealed record SaveLot(string Good, string Origin, int Day, decimal Cost, decimal Tax = 0, bool LossOk = false);
public sealed record SaveLeg(string A, string B, int Km, double StartOffset);
public sealed record SaveData(int Version, string CityId, int Day, double TimeDays, decimal Cash, ulong Rng,
    List<SaveLot> Cargo, List<string> Horses, int Wagons, int FoodPortion, bool Hungry, int HungerDebt,
    int NegativeDays, int PositiveStreak, bool Bankrupt, int StallDays, Encounter? Pending,
    List<SaveLeg>? Legs, double JourneyPos, int LegIndex, double LegEndOffset,
    Dictionary<string, double> SkillXp, Dictionary<string, double> Invest, Dictionary<string, double> FoodGauge,
    Dictionary<string, MarketMemory> Memory, Dictionary<string, double> MarketStock, Dictionary<string, int[]> Stables,
    Dictionary<string, double>? Fulfillment = null, ulong? MarketRng = null, int RumorDay = -1, string? RumorCity = null, int RumorIndex = 0);

public sealed partial class Simulation
{
    public string Save() => JsonSerializer.Serialize(new SaveData(2, CityId, Day, _timeDays, Cash, _rng,
        _cargo.Select(l => new SaveLot(l.Good, l.Origin, l.Day, l.Cost, l.Tax, l.LossOk)).ToList(), _horses.ToList(), Wagons,
        _foodPortion, Hungry, HungerDebt, NegativeDays, _positiveStreak, Bankrupt, _stallDays, PendingEncounter,
        ActiveJourney?.Legs.Select(l => new SaveLeg(l.A, l.B, l.Road.Km, l.StartOffset)).ToList(),
        _journeyPos, _legIndex, _legEndOffset, new(SkillXp), new(Invest), new(FoodGauge),
        new(_memory), Market.ExportStock(), Stables.Export(), Market.ExportFulfillment(), Market.RngState,
        _rumorDay, _rumorCity, _rumorIndex));

    public static Simulation Load(Balance rules, string json)
    {
        var s = JsonSerializer.Deserialize<SaveData>(json) ?? throw new InvalidDataException("Empty save");
        if (s.Version != 2) throw new InvalidDataException($"Unsupported save version {s.Version} (P1c switched roads to km)");
        var sim = new Simulation(rules, s.CityId)
        {
            Day = s.Day, Cash = s.Cash, Wagons = s.Wagons, Hungry = s.Hungry, HungerDebt = s.HungerDebt,
            NegativeDays = s.NegativeDays, Bankrupt = s.Bankrupt, PendingEncounter = s.Pending
        };
        sim._timeDays = s.TimeDays;
        sim._rng = s.Rng;
        sim._cargo.AddRange(s.Cargo.Select(l => new Lot(l.Good, l.Origin, l.Day, l.Cost, l.Tax, l.LossOk)));
        sim._horses.Clear();
        sim._horses.AddRange(s.Horses);
        sim._foodPortion = s.FoodPortion;
        sim._positiveStreak = s.PositiveStreak;
        sim._stallDays = s.StallDays;
        foreach (var (k, v) in s.SkillXp) sim.SkillXp[k] = v;
        foreach (var (k, v) in s.Invest) sim.Invest[k] = v;
        foreach (var (k, v) in s.FoodGauge) sim.FoodGauge[k] = v;
        sim._memory.Clear();
        foreach (var (k, v) in s.Memory) sim._memory[k] = v;
        sim.Market.ImportStock(s.MarketStock);
        sim.Market.ImportFulfillment(s.Fulfillment);
        if (s.MarketRng is { } mr) sim.Market.RngState = mr;
        sim._rumorDay = s.RumorDay; sim._rumorCity = s.RumorCity ?? ""; sim._rumorIndex = s.RumorIndex;
        sim.Stables.Import(s.Stables);
        if (s.Legs is { Count: > 0 } legs)
        {
            sim.ActiveJourney = new TravelPlan(legs.Select(l => new TravelLeg(new Route(l.A, l.B, l.Km), l.StartOffset)).ToArray());
            sim._journeyPos = s.JourneyPos;
            sim._legIndex = s.LegIndex;
            sim._legEndOffset = s.LegEndOffset;
        }
        sim.UpdateTravelDaysLeft();
        return sim;
    }
}
