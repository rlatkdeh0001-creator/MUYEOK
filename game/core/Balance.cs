using System.Text.Json;
using System.Text.Json.Serialization;

namespace Muyeok.Core;

public sealed record TimeRules(int GameDaysPerMonth, int RealSecondsPerGameDayAuto);
public sealed record TickSchedule(bool Enabled = false, int NpcDays = 1, int FulfillmentDays = 1, bool OfflineBatch = false);
public sealed record WorkshopNpcRules([property: JsonRequired] double InflowMult,
    [property: JsonRequired] int SupplyDays, [property: JsonRequired] double FulfillmentShare,
    [property: JsonRequired] double ReviveShare, [property: JsonRequired] int ReviveDays);
public sealed record CargoMergeRules(bool Enabled = false, decimal PriceTolerance = 0, int MaxDayGap = 0);
public sealed record StartParty(string[] Horses, int Wagons);
// CargoCapacity is an optional override for tests; normally capacity is derived from the party.
public sealed record PlayerRules(decimal StartingCash, int? CargoCapacity = null, StartParty? StartParty = null);
public sealed record PriceNoise(double DailySd, double Revert, double Max);
public sealed record EventEffect(string[]? Classes = null, string[]? Goods = null, double P = 1, double C = 1);
/// <summary>A national event (user decision 2026-12-04: a whole country). Roll: harvest, season, daily, war or postwar.</summary>
public sealed record NationalEvent([property: JsonPropertyName("ko")] string Name, string Roll, EventEffect[] Effects,
    double ChancePerYear = 0, Dictionary<string, double>? ChanceByRealm = null, Dictionary<string, double>? ChanceIf = null,
    int MinDays = 30, int MaxDays = 60, int[]? LeadDays = null, int? RollDay = null,
    double EncounterMult = 1, double SpeedMult = 1, double FlowMult = 1, double TariffMult = 1)
{
    public double Chance(string realm) => ChanceByRealm?.TryGetValue(realm, out var c) == true ? c : ChancePerYear;

    /// <summary>Target price multiplier for a listing (producer: p, otherwise c).</summary>
    public double Mult(string cls, string good, bool producer)
    {
        var m = 1.0;
        foreach (var e in Effects)
            if (e.Classes?.Contains(cls) == true || (good.Length > 0 && e.Goods?.Contains(good) == true))
                m *= producer ? e.P : e.C;
        return m;
    }
}
public sealed record HarvestRules(int DayOfYear, Dictionary<string, double> Normal, Dictionary<string, double> AfterWar,
    Dictionary<string, double> AfterFamine);
public sealed record EventRules(Dictionary<string, NationalEvent> Events, HarvestRules Harvest, double[] RecoveryRateMult,
    int RecoveryDays, int FamineMemoryDays);
public sealed record RumorRules(decimal Fee, double Threshold, double CapitalWorldChance = 0.5);
public sealed record PriceRules(double Elasticity, double MinRatio, double MaxRatio, int TargetDays,
    double BackgroundTradeRate, int WarmupDays, Dictionary<string, double>? ElasticityByClass = null,
    double[]? ProducerBand = null, double[]? ConsumerBand = null, PriceNoise? Noise = null,
    [property: JsonIgnore] EventRules? Events = null)
{
    /// <summary>Price band around the base (user decision 2026-12-04): where the city sells −50%~+50%, where it buys −50%~+100%.</summary>
    public (double Lo, double Hi) Band(bool producer) =>
        (producer ? ProducerBand : ConsumerBand) is { Length: 2 } b ? (b[0], b[1]) : (MinRatio, MaxRatio);

    public double ForClass(string category) => ElasticityByClass?.GetValueOrDefault(category, Elasticity) ?? Elasticity;
}
public sealed record Good([property: JsonPropertyName("ko")] string Name, int Category,
    [property: JsonPropertyName("class")] string Class, double Base, int? ShelfLifeDays);
public sealed record City([property: JsonPropertyName("ko")] string Name,
    Dictionary<string, double> Prod, int Pop = 100, bool Foreign = false, string? Language = null,
    string Realm = "tiel_empire", Dictionary<string, double>? PriceLevel = null, bool Capital = false);
public sealed record Route(string A, string B, double Km, string Tier = RoadTier.Dirt)
{
    public bool Offroad => Tier == RoadTier.None;
    public Route Reverse() => this with { A = B, B = A };
}
public sealed record FoodRule(string[] Classes);
public sealed record Ingredient(string Input, double UnitsPerOutput);
public sealed record Recipe(Ingredient[] Inputs)
{
    // Keep the single-input API for the frozen 12-city tests. Never discard a second material.
    [JsonIgnore] public string Input => Inputs.Single().Input;
    [JsonIgnore] public double UnitsPerOutput => Inputs.Single().UnitsPerOutput;

    internal static Recipe Read(JsonElement row, JsonSerializerOptions options)
    {
        if (!row.TryGetProperty("inputs", out var list))
            return new([row.Deserialize<Ingredient>(options)!]);
        if (list.ValueKind != JsonValueKind.Array || row.TryGetProperty("input", out _) || row.TryGetProperty("units_per_output", out _))
            throw new InvalidDataException("Choose either input or inputs for a workshop");
        return new(list.Deserialize<Ingredient[]>(options)!);
    }
}

public sealed record SupplyRules(int PerPersonMonth, int PerHorseMonth, double StarveSpeedMult, string ForcedFoodGood, decimal InnMultiplier);
public sealed record FinanceRules(decimal InterestMonthlyBase, decimal InterestStep, decimal InterestMax,
    int BankruptcyNegativeDays, int ResetPositiveDays);
public sealed record Breed([property: JsonPropertyName("ko")] string Name, int Pack, decimal? Price,
    decimal UpkeepMonth, double? DesertSpeedPerHead = null, int? DesertSpeedCapHeads = null);
public sealed record Wagon([property: JsonPropertyName("ko")] string Name, int HorsesPerWagon, int Cargo, double Speed,
    double Mountain, decimal Price, decimal UpkeepMonth);
public sealed record HorseStock(int Stock, int RestockDays);
public sealed record TransportRules(Dictionary<string, Breed> Breeds, Wagon Wagon,
    Dictionary<string, Dictionary<string, HorseStock>> HorseStock);
public sealed record Unrequested(double PriceMult, double LatentWeight);
public sealed record NeedGroup([property: JsonPropertyName("ko")] string Name, string[] Goods, double Elasticity);
public sealed record NeedTier(int Pop, Dictionary<string, double> Needs);
public sealed record CategoryNeed(int Pop);
/// <summary>City growth (P2): checked every CheckDays from the 30-day fulfillment. Crossing a population tier needs
/// GateFoodDays of food need delivered by merchants (the food gauge, user decision 2026-12-04).</summary>
public sealed record GrowthRules(int CheckDays, double GrowMin, double GrowMax, double ShrinkMin, double ShrinkMax, int MinPop, double GateFoodDays);
public sealed record NeedPerGroup(double PerDecade);
public sealed record PopulationRules(double SqrtCoef, double PerCapita,
    double GrowAt, double ShrinkBelow, int FulfillmentEmaDays, int[] Tiers, Unrequested Unrequested, NeedPerGroup NeedPerGroup, double ResaleCap = 0.9,
    GrowthRules? Growth = null)
{
    /// <summary>Daily need of one group: 100 when its category opens, +100 each time the population grows tenfold,
    /// smooth in between (user decision 2026-12-04). A 10,000 city: category 1 → 300, 2 → 200, 3 → 100 per tab.</summary>
    public double GroupNeed(int pop, int opensAt) => NeedPerGroup.PerDecade * (1 + Math.Log10((double)pop / opensAt));

    /// <summary>Need groups = GOODS.md classes (tabs) that have goods; filled by any good of the class (user decision 2026-12-04).</summary>
    public Dictionary<string, NeedGroup> NeedGroups { get; init; } = new();
    public NeedTier[] NeedTiers { get; init; } = Array.Empty<NeedTier>();

    /// <summary>Need groups a city asks for: tiers add up as the population grows (user decision 2026-12-04).</summary>
    public Dictionary<string, double> Needs(City city) => Needs(city.Pop);

    public Dictionary<string, double> Needs(int pop)
    {
        var needs = new Dictionary<string, double>();
        foreach (var tier in NeedTiers.Where(t => pop >= t.Pop))
            foreach (var (group, opensAt) in tier.Needs) needs.TryAdd(group, opensAt);
        return needs;
    }

    public string? GroupOf(string good) => GroupIndex.GetValue(NeedGroups, BuildGroupIndex).GetValueOrDefault(good);

    // good → first need group containing it; asked once per traded unit, so cached per NeedGroups table.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Dictionary<string, NeedGroup>, Dictionary<string, string>> GroupIndex = new();

    private static Dictionary<string, string> BuildGroupIndex(Dictionary<string, NeedGroup> groups)
    {
        var index = new Dictionary<string, string>();
        foreach (var (key, group) in groups)
            foreach (var good in group.Goods) index.TryAdd(good, key);
        return index;
    }

    /// <summary>Market population: linear up to 10,000, then 100 × √P (user decision 2026-12-04).</summary>
    public double MarketPop(int pop) => Math.Min(pop, SqrtCoef * Math.Sqrt(pop));
    public double Scale(int pop) => MarketPop(pop) * PerCapita;
}
public sealed record BackgroundTrade(Dictionary<string, double> RoadOpenness, Dictionary<string, double> WarFactor);
public sealed record InvestSplit(double SellCity, double OriginCity);
public sealed record MeritRules(double RefKm, double DistCap, InvestSplit InvestSplit);

public sealed record MonsterTier([property: JsonPropertyName("ko")] string Name, double Power, int Loot, double LoseCargo,
    int FleeDays, double FleeCargo, bool Avoids);
public sealed record PowerRules(double PerPerson, double PerHorse, double PerWagon);
public sealed record EncounterRules(Dictionary<string, string> RoadRisk, Dictionary<string, double> ChancePerDay,
    Dictionary<string, Dictionary<string, double>> TierWeights, Dictionary<string, MonsterTier> Tiers,
    double AvoidRatio, int LoseDelayDays, string LootGood, PowerRules Power)
{
    public string Risk(string a, string b) =>
        RoadRisk.GetValueOrDefault($"{a}|{b}") ?? RoadRisk.GetValueOrDefault($"{b}|{a}") ?? "low";
}
public sealed record ForeignTrade(decimal Tariff);
/// <summary>Meeting a rival caravan on the road (user decision 2026-12-10: rob, take its price news or let it pass; the
/// numbers are drafts): within <see cref="ContactKm"/> on one road the caravans meet, the winner of a fight takes up to
/// <see cref="RobShare"/> of the loser's goods (as many as it has room for), and roads are watched every
/// <see cref="CheckDays"/> while the player travels.</summary>
public sealed record RivalMeetRules(double ContactKm, double RobShare, double CheckDays, double DearBase = 60, double WeakWin = 0.8,
    double CalcWin = 0.5);
/// <summary>The 3D map (user decision 2026-12-10: a light map of dots and lines; models come later). 1 = 1 km, +x east,
/// +z south. Roads list only their bends, in the order of <c>routes_km</c>.</summary>
public sealed record MapLayout(Dictionary<string, double[]> Cities, Dictionary<string, double[][]> Roads,
    Dictionary<string, string> RealmColors, Dictionary<string, double[][]>? OffroadBends = null);
/// <summary>A 상행 원칙 (user decision 2026-12-10, GROWTH.md 1.1): what the player's own caravan does about a sale at a
/// loss (avoid / allow), a monster (always_flee / fight_if_likely / always_fight) and a rival caravan (ignore / share_ok /
/// attack) when nobody chooses on screen.</summary>
public sealed record TradePolicy(string Loss, string Monster, string Rival);
/// <summary>One value of a 상행 원칙 row.</summary>
public sealed record PolicyChoice(string Id, [property: JsonPropertyName("ko")] string Name);
/// <summary>One row of the 상행 원칙 window, its values from left to right.</summary>
public sealed record PolicyRow(string Id, [property: JsonPropertyName("ko")] string Name, PolicyChoice[] Values);
/// <summary>The 상행 원칙 window: start values, rows, the win chance "fight if likely" and "attack" need (50%, user
/// decision 2026-12-10) and whether the arrows wrap round at either end (draft).</summary>
public sealed record TradePolicyRules(TradePolicy Start, PolicyRow[] Rows, double FightMinWin = 0.5, bool Wrap = true);
/// <summary>A monster-repelling potion of the general store (user decision 2026-12-10, MONSTERS.md 4): spend one to flee
/// from a monster of a covered tier without losing goods or days. Prices and covers are drafts.</summary>
public sealed record Potion(string Id, [property: JsonPropertyName("ko")] string Name, string Short, decimal Price, string[] Covers);
/// <summary>The general store: the player's own (user decision 2026-12-10, "잡화점은 유저만의 것"); every city has one (draft).</summary>
public sealed record GeneralStore(Potion[] Potions);
public sealed record ManualTravel(double SpeedMult);
public sealed record OfflineRules(bool PauseOnCloseDefault);
public sealed record SizePenalty(int FreeAnimals, double PenaltyPerExtra, double MinMult);
public sealed record SurfaceRules(double SpeedMult);
public sealed record OffroadRules(double DistanceMult, double SpeedMult);
public sealed record TravelRules(double BaseKmPerDay, SizePenalty SizePenalty, OffroadRules? Offroad = null,
    SurfaceRules? Dirt = null, RoadLink[]? Links = null, SurfaceRules? Gravel = null,
    SurfaceRules? Paved = null, SurfaceRules? Imperial = null, RoadProgressRules? Progression = null)
{
    internal bool Tiered => Gravel != null || Paved != null || Imperial != null;
    internal double Speed(string tier) => tier switch
    {
        RoadTier.None => Offroad!.SpeedMult,
        RoadTier.Dirt => Dirt!.SpeedMult,
        RoadTier.Gravel => Gravel!.SpeedMult,
        RoadTier.Paved => Paved!.SpeedMult,
        RoadTier.Imperial => Imperial!.SpeedMult,
        _ => throw new InvalidDataException($"Unknown road tier: {tier}")
    };
}
public sealed record TradeLevelRules(double XpBase, double Growth, int MaxLevel, int FreeAnimalsPerTotalLevel);

public sealed record Balance(TimeRules Time, PlayerRules Player, PriceRules PriceModel,
    Dictionary<string, Good> Goods, Dictionary<string, City> Cities, FoodRule FoodRule,
    Route[] Routes, SupplyRules Supply, FinanceRules Finance, TransportRules Transport,
    Dictionary<string, string[]> Facilities, string[][] MountainRoutes, PopulationRules Population,
    BackgroundTrade BackgroundTrade, MeritRules Merit, string[][] DesertRoutes, ForeignTrade ForeignTrade,
    ManualTravel ManualTravel, EncounterRules Encounters, OfflineRules Offline, TravelRules Travel, TradeLevelRules TradeLevel)
{
    /// <summary>Country names (realm id → Korean name).</summary>
    public Dictionary<string, string> Realms { get; init; } = new();
    public RumorRules Rumors { get; init; } = new(5m, 0.3);
    /// <summary>AI companies at the chosen difficulty (P2).</summary>
    public RivalRules[] Rivals { get; init; } = Array.Empty<RivalRules>();
    public RivalBase[] RivalCompanies { get; init; } = Array.Empty<RivalBase>();
    public Dictionary<string, RivalLevel> RivalLevels { get; init; } = new();
    public string RivalDifficulty { get; init; } = "normal";
    /// <summary>Rivals: days after which an old price is taken as half way back to usual, and ledger lines kept (drafts).</summary>
    public double RivalMemoryFadeDays { get; init; } = 30;
    public int RivalLedgerKeep { get; init; } = 1000;
    /// <summary>Meeting rival caravans on the road; null switches meetings off.</summary>
    public RivalMeetRules? RivalMeet { get; init; }
    /// <summary>Positions in km and bends for the built roads.</summary>
    public MapLayout? Map { get; init; }
    // A copied Balance with new coordinates or roads must not reuse the old graph.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Balance, Route[]> TravelMaps = new();
    public int SaveVersion => Travel.Links is null ? 3 : 4;
    public Route[] TravelRoutes => Travel.Links is null ? Routes : TravelMaps.GetValue(this, RoadNetwork.Build);

    /// <summary>The 상행 원칙 (P2d-1); null keeps the rules from before it (fight at 50% offline, let rivals pass).</summary>
    public TradePolicyRules? PolicyRules { get; init; }
    /// <summary>The general store and its potions (P2d-1); null means no store.</summary>
    public GeneralStore? Store { get; init; }
    public AutoTradeRules? AutoTrade { get; init; }
    public Dictionary<string, Recipe> Processing { get; init; } = new();
    public WorkshopNpcRules? WorkshopNpcSupply { get; init; }
    public TickSchedule Schedule { get; init; } = new();
    public WarCycleRules? WarCycle { get; init; }
    public CargoMergeRules CargoMerge { get; init; } = new();

    /// <summary>Same world with the rivals at another difficulty (easy, normal, hard, master). Every level starts like the
    /// player and grows by the player's rules; the level only changes how well the rival judges (user decision 2026-12-10).</summary>
    public Balance WithRivalDifficulty(string level)
    {
        if (!RivalLevels.TryGetValue(level, out var l)) throw new ArgumentException("Unknown difficulty", nameof(level));
        return this with { RivalDifficulty = level, Rivals = RivalCompanies.Select(b => new RivalRules(b.Id, b.Name, b.StartCity,
            Player.StartingCash, l.PriceError, b.Reserve, l.Ambition, l.ReachLegs, l.Depth, RivalMemoryFadeDays, RivalLedgerKeep,
            l.Rob, PlanResupply: level == "master")).ToArray() };
    }

    public static Balance Load(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var root = json.RootElement;
        var balance = new Balance(
            root.GetProperty("time").Deserialize<TimeRules>(options)!,
            root.GetProperty("player").Deserialize<PlayerRules>(options)!,
            LoadPrices(root.GetProperty("price_model"), options),
            root.GetProperty("goods").Deserialize<Dictionary<string, Good>>(options)!,
            root.GetProperty("cities").Deserialize<Dictionary<string, City>>(options)!,
            root.GetProperty("food_rule").Deserialize<FoodRule>(options)!,
            root.GetProperty("routes_km").EnumerateArray()
                .Select(r => new Route(r[0].GetString()!, r[1].GetString()!, r[2].GetDouble())).ToArray(),
            root.GetProperty("supply").Deserialize<SupplyRules>(options)!,
            root.GetProperty("finance").Deserialize<FinanceRules>(options)!,
            LoadTransport(root.GetProperty("transport"), options),
            root.GetProperty("facilities").EnumerateObject()
                .Where(p => p.Value.ValueKind == JsonValueKind.Array)
                .ToDictionary(p => p.Name, p => p.Value.EnumerateArray().Select(x => x.GetString()!).ToArray()),
            root.GetProperty("mountain_routes").Deserialize<string[][]>(options)!,
            LoadPopulation(root, options),
            root.GetProperty("background_trade").Deserialize<BackgroundTrade>(options)!,
            root.GetProperty("merit").Deserialize<MeritRules>(options)!,
            root.GetProperty("desert_routes").Deserialize<string[][]>(options)!,
            root.GetProperty("foreign_trade").Deserialize<ForeignTrade>(options)!,
            root.GetProperty("manual_travel").Deserialize<ManualTravel>(options)!,
            root.GetProperty("encounters").Deserialize<EncounterRules>(options)!,
            root.GetProperty("offline").Deserialize<OfflineRules>(options)!,
            root.GetProperty("travel").Deserialize<TravelRules>(options)!,
            root.GetProperty("trade_level").Deserialize<TradeLevelRules>(options)!);
        if (root.TryGetProperty("war_cycle", out var cycle))
        {
            var war = cycle.Deserialize<WarCycleRules>(options);
            if (war is not { TensionDays: > 0, WarDays: > 0, PostwarDays: > 0 })
                throw new InvalidDataException("War phases require positive lengths");
            bool hasShare = cycle.TryGetProperty("npc_gauge_share", out var share);
            bool hasDebuff = cycle.TryGetProperty("empire_offense_debuff", out var debuff);
            // Old offline inputs omit both keys. New automatic worlds must provide both.
            if ((war.Auto || hasShare || hasDebuff) && (!hasShare || !hasDebuff ||
                !WarFoodRatio.MatchesShare(share.GetRawText(), war.NpcGaugeShare) ||
                !WarFoodRatio.MatchesShare(debuff.GetRawText(), war.EmpireOffenseDebuff)))
                throw new InvalidDataException("Invalid NPC gauge share or empire offense debuff");
            // W1 fixtures have no gauge keys and allow manual starts only.
            if (war.Auto || hasShare || cycle.TryGetProperty("gauge_threshold_days", out _) ||
                cycle.TryGetProperty("rumor_fill_ratio", out _) || cycle.TryGetProperty("tension_effects", out _))
            {
                if (!(war.GaugeThresholdDays > 0 && double.IsFinite(war.GaugeThresholdDays) &&
                    war.RumorFillRatio is > 0 and <= 1))
                    throw new InvalidDataException("Invalid realm food threshold or rumour fraction");
                // Opening ratios are saved as finite doubles. A city contributes at least one
                // decade when open and at most 1 + log10(int.MaxValue) for any valid population.
                var one = war.GaugeThresholdDays * balance.Population.NeedPerGroup.PerDecade;
                if (!(one > 0) || !double.IsFinite((double)long.MaxValue / one) ||
                    !double.IsFinite(one * (1 + Math.Log10(int.MaxValue)) * balance.Cities.Count))
                    throw new InvalidDataException("War opening ratio outside representable range");
                if (!WarFoodRatio.MatchesDays(cycle.GetProperty("gauge_threshold_days").GetRawText(), war.GaugeThresholdDays))
                    throw new InvalidDataException("gauge_threshold_days must match its 15-significant-digit representation");
                if (balance.PriceModel.Events is not { } events || war.TensionEffects is not { Length: > 0 } effects ||
                    effects.Any(e => e is not { Classes.Length: > 0, P: > 0, C: > 0 } || e.Goods != null ||
                        e.Classes.Any(string.IsNullOrWhiteSpace) || !double.IsFinite(e.P) || !double.IsFinite(e.C)) ||
                    !events.Events.TryAdd("tension", new NationalEvent("전운", "tension", effects)))
                    throw new InvalidDataException("Invalid tension event");
            }
            balance = balance with { WarCycle = war };
        }
        if (root.TryGetProperty("tick_schedule", out var schedule))
            balance = balance with { Schedule = schedule.Deserialize<TickSchedule>(options)! };
        if (root.TryGetProperty("cargo_merge", out var merge))
            balance = balance with { CargoMerge = merge.Deserialize<CargoMergeRules>(options)! };
        if (root.TryGetProperty("realms", out var realms))
            balance = balance with { Realms = realms.Deserialize<Dictionary<string, string>>(options)! };
        foreach (var pair in balance.WarCycle?.InitialAlliances ?? [])
            if (pair is not [string a, string b] || a == b || !balance.Realms.ContainsKey(a) || !balance.Realms.ContainsKey(b))
                throw new InvalidDataException("Each initial alliance requires two different known realms");
        if (root.TryGetProperty("rivals", out var rivals))
        {
            balance = balance with {
                RivalCompanies = rivals.GetProperty("companies").Deserialize<RivalBase[]>(options)!,
                RivalLevels = rivals.GetProperty("levels").EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object)
                    .ToDictionary(p => p.Name, p => p.Value.Deserialize<RivalLevel>(options)!),
                RivalMemoryFadeDays = rivals.GetProperty("memory_fade_days").GetDouble(),
                RivalLedgerKeep = rivals.GetProperty("ledger_keep").GetInt32() };
            balance = balance.WithRivalDifficulty(rivals.GetProperty("difficulty").GetString()!);
        }
        if (root.TryGetProperty("rumors", out var rumors))
            balance = balance with { Rumors = rumors.Deserialize<RumorRules>(options)! };
        if (root.TryGetProperty("rival_meet", out var meet))
            balance = balance with { RivalMeet = meet.Deserialize<RivalMeetRules>(options)! };
        if (root.TryGetProperty("map", out var map))
            balance = balance with { Map = map.Deserialize<MapLayout>(options)! };
        if (root.TryGetProperty("trade_policy", out var policy))
            balance = balance with { PolicyRules = policy.Deserialize<TradePolicyRules>(options)! };
        if (root.TryGetProperty("general_store", out var store))
            balance = balance with { Store = store.Deserialize<GeneralStore>(options)! };
        if (root.TryGetProperty("auto_trade", out var auto))
        {
            balance = balance with { AutoTrade = auto.Deserialize<AutoTradeRules>(options)! };
            if (balance.AutoTrade.ProvisionPaddingDays is double padding && (!double.IsFinite(padding) || padding < 0))
                throw new InvalidDataException("auto_trade.provision_padding_days must be finite and nonnegative");
        }
        if (root.TryGetProperty("workshop_npc_supply", out var supply))
        {
            var rules = supply.Deserialize<WorkshopNpcRules>(options);
            if (rules is not { InflowMult: >= 0 and <= 1, SupplyDays: > 0, FulfillmentShare: > 0 and <= 1,
                ReviveShare: >= 0 and < 1, ReviveDays: > 0 })
                throw new InvalidDataException("Invalid workshop_npc_supply ratios or days");
            balance = balance with { WorkshopNpcSupply = rules };
        }
        if (root.TryGetProperty("processing", out var processing))
            balance = balance with { Processing = processing.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object)
                .ToDictionary(p => p.Name, p => Recipe.Read(p.Value, options)) };
        var version = root.TryGetProperty("save_version", out var schema) ? schema.GetInt32() : 3;
        if (version != balance.SaveVersion || (version == 3 && (balance.Travel.Dirt != null || balance.Travel.Offroad != null ||
            balance.Travel.Tiered || balance.Travel.Progression != null)))
            throw new InvalidDataException("Road tiers require a v4 world with travel.links");
        _ = balance.TravelRoutes; // Validate the network before building the market or map.
        return balance;
    }

    private static PriceRules LoadPrices(JsonElement e, JsonSerializerOptions options)
    {
        var rules = e.Deserialize<PriceRules>(options)!;
        if (!e.TryGetProperty("national_events", out var ev)) return rules;
        var events = ev.GetProperty("events").EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object)
            .ToDictionary(p => p.Name, p => p.Value.Deserialize<NationalEvent>(options)!);
        var harvest = ev.GetProperty("harvest");
        Dictionary<string, double> Table(string name) => harvest.GetProperty(name).Deserialize<Dictionary<string, double>>(options)!;
        return rules with { Events = new EventRules(events,
            new HarvestRules(harvest.GetProperty("day_of_year").GetInt32(), Table("normal"), Table("after_war"), Table("after_famine")),
            ev.GetProperty("recovery_rate_mult").Deserialize<double[]>(options)!, ev.GetProperty("recovery_days").GetInt32(),
            ev.GetProperty("famine_memory_days").GetInt32()) };
    }

    /// <summary>Builds need groups from the goods' classes and the category → population tiers.</summary>
    private static PopulationRules LoadPopulation(JsonElement root, JsonSerializerOptions options)
    {
        var pop = root.GetProperty("population").Deserialize<PopulationRules>(options)!;
        var goods = root.GetProperty("goods").Deserialize<Dictionary<string, Good>>(options)!;
        var prices = root.GetProperty("price_model").Deserialize<PriceRules>(options)!;
        var byCategory = root.GetProperty("population").GetProperty("need_by_category").EnumerateObject()
            .Where(p => p.Value.ValueKind == JsonValueKind.Object)
            .ToDictionary(p => int.Parse(p.Name), p => p.Value.Deserialize<CategoryNeed>(options)!);
        var groups = goods.GroupBy(g => g.Value.Class).ToDictionary(c => c.Key, c => new NeedGroup(c.Key,
            c.Select(g => g.Key).ToArray(), prices.ForClass(c.Key)));
        var tiers = byCategory.OrderBy(c => c.Value.Pop).Select(c => new NeedTier(c.Value.Pop, goods.Values
            .Where(g => g.Category == c.Key).Select(g => g.Class).Distinct().ToDictionary(cls => cls, _ => (double)c.Value.Pop))).ToArray();
        return pop with { NeedGroups = groups, NeedTiers = tiers };
    }

    private static TransportRules LoadTransport(JsonElement t, JsonSerializerOptions options) => new(
        t.GetProperty("breeds").Deserialize<Dictionary<string, Breed>>(options)!,
        t.GetProperty("wagon").Deserialize<Wagon>(options)!,
        t.GetProperty("horse_stock").EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object)
            .ToDictionary(p => p.Name, p => p.Value.Deserialize<Dictionary<string, HorseStock>>(options)!));

    public bool IsMountain(string a, string b) =>
        MountainRoutes.Any(r => (r[0] == a && r[1] == b) || (r[0] == b && r[1] == a));

    public bool IsDesert(string a, string b) =>
        DesertRoutes.Any(r => (r[0] == a && r[1] == b) || (r[0] == b && r[1] == a));

    public bool HasFacility(string city, string facility) =>
        Facilities.TryGetValue(city, out var list) && list.Contains(facility);
}
