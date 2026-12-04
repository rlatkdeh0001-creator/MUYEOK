using Godot;
using Muyeok.Core;
using GDict = Godot.Collections.Dictionary;
using GArray = Godot.Collections.Array<Godot.Collections.Dictionary>;

public partial class EconomyBridge : Node
{
    [Signal] public delegate void ChangedEventHandler();
    private Simulation _sim = null!;
    private int _speed = 1;
    private readonly Queue<string> _notes = new();

    public override void _Ready()
    {
        var path = ProjectSettings.GlobalizePath("res://");
        var rules = Balance.Load(Path.Combine(path, "..", "balance-data", "p0_economy.json"));
        _sim = new Simulation(rules, "kornfeld");
        Note("코른펠트 시장에서 시작했습니다.");
    }

    public override void _Process(double delta)
    {
        if (_speed == 0) return;
        var traveling = _sim.Destination is not null;
        if (!_sim.AdvanceTime(delta * _speed / _sim.Rules.Time.RealSecondsPerGameDayAuto)) return;
        if (traveling && _sim.Destination is null) Note($"{CityName(_sim.CityId)} 도착");
        EmitSignal(SignalName.Changed);
    }

    public void SetSpeed(int speed)
    {
        if (speed is not (0 or 1 or 10 or 60)) return;
        _speed = speed;
        EmitSignal(SignalName.Changed);
    }

    public void TravelTo(string city, bool directOnly)
    {
        if (!(directOnly ? _sim.BeginDirectTravel(city) : _sim.BeginTravel(city))) return;
        Note($"출발: {Describe(_sim.ActiveJourney!)}");
        EmitSignal(SignalName.Changed);
    }

    public void ExecuteTrade(string good, bool buy, int units)
    {
        var quote = _sim.Trade(good, buy, units);
        if (quote.Allowed) Note($"{_sim.Rules.Goods[good].Name} {quote.Units}개 {(buy ? "구매" : "판매")} · {quote.Total:F2} (평균 {quote.Average:F2})");
        EmitSignal(SignalName.Changed);
    }

    public GDict Preview(string good, bool buy, int units)
    {
        var q = _sim.Quote(good, buy, units);
        return new GDict { ["allowed"] = q.Allowed, ["units"] = q.Units, ["total"] = $"{q.Total:F2}",
            ["average"] = $"{q.Average:F2}", ["reason"] = q.Failure switch
            {
                TradeFailure.InTransit => "이동 중에는 거래할 수 없습니다.",
                TradeFailure.NoListing => "이 도시에서 거래하지 않는 품목입니다.",
                TradeFailure.NoStock => "시장 재고가 부족합니다.",
                TradeFailure.NoSpace => "적재 공간이 부족합니다.",
                TradeFailure.NoCash => "소지금이 부족합니다.",
                TradeFailure.NoCargo => "판매 가능한 보유량이 부족합니다.",
                TradeFailure.Expired => "유통기한이 지난 짐은 팔 수 없습니다.",
                TradeFailure.Loss => "매입 도시가 아닌 곳에서는 식료품을 손해 보고 팔 수 없습니다.",
                _ => ""
            } };
    }

    public GDict Snapshot()
    {
        var rules = _sim.Rules;
        var local = _sim.Destination is null;
        var goods = new GArray();
        foreach (var (id, good) in rules.Goods)
        {
            var listing = local && _sim.Market.HasListing(_sim.CityId, id);
            var quantity = _sim.Quantity(id);
            var expires = _sim.DaysLeft(id);
            var expired = _sim.ExpiredCount(id);
            var expiry = expires is int d ? $"{d}일" : "—";
            if (expired > 0) expiry = _sim.FreshDaysLeft(id) is int fresh ? $"{fresh}일 / 만료 {expired}" : $"만료 {expired}개";
            goods.Add(new GDict { ["id"] = id, ["name"] = good.Name, ["listed"] = listing, ["class"] = $"{good.Category} · {good.Class}",
                ["stock"] = listing ? $"{_sim.Market.Stock(_sim.CityId, id):F1}" : "—",
                ["price"] = listing ? $"{_sim.Market.Price(_sim.CityId, id):F2}" : "—",
                ["quantity"] = quantity, ["cost"] = quantity > 0 ? $"{_sim.AverageCost(id):F2}" : "—",
                ["expiry"] = expiry });
        }
        var routes = new GArray();
        if (local)
            foreach (var route in _sim.Connections())
                routes.Add(new GDict { ["id"] = route.City, ["name"] = CityName(route.City), ["days"] = route.Days });
        var memory = new GArray();
        var previews = new GDict();
        foreach (var (id, city) in rules.Cities)
        {
            if (local && _sim.FindRoute(id) is { } route)
                previews[id] = Describe(route);
            memory.Add(_sim.LastSeen.TryGetValue(id, out var last)
                ? new GDict { ["id"] = id, ["city"] = city.Name, ["age"] = $"마지막으로 본 값 ({_sim.Day - last.Day}일 전)",
                    ["prices"] = string.Join(" · ", last.Prices.Select(p => $"{rules.Goods[p.Key].Name} {p.Value:F2}")) }
                : new GDict { ["id"] = id, ["city"] = city.Name, ["age"] = "미방문", ["prices"] = "—" });
        }
        var roads = new GArray();
        foreach (var route in rules.Routes)
            roads.Add(new GDict { ["a"] = route.A, ["b"] = route.B, ["days"] = route.Days });
        var active = _sim.ActiveJourney;
        var legs = new GArray();
        if (active is not null)
            foreach (var leg in active.Legs)
                legs.Add(new GDict { ["a"] = leg.A, ["b"] = leg.B, ["days"] = leg.Days });
        var monthDays = rules.Time.GameDaysPerMonth;
        var monthIndex = _sim.Day / monthDays;
        return new GDict { ["city_id"] = _sim.CityId, ["place"] = local ? CityName(_sim.CityId) : $"{CityName(_sim.CityId)} → {CityName(_sim.Destination!)} 이동 중 · { _sim.TravelDaysLeft}일 남음",
            ["day"] = _sim.Day, ["date"] = $"{monthIndex / 12 + 1}년 {monthIndex % 12 + 1}월 {_sim.Day % monthDays + 1}일",
            ["cash"] = (double)_sim.Cash, ["cash_text"] = $"{_sim.Cash:F2}", ["cargo"] = _sim.CargoCount,
            ["capacity"] = rules.Player.CargoCapacity, ["speed"] = _speed, ["traveling"] = !local,
            ["goods"] = goods, ["routes"] = routes, ["memory"] = memory, ["roads"] = roads,
            ["destination"] = _sim.Destination ?? "", ["travel_days_left"] = _sim.TravelDaysLeft,
            ["previews"] = previews, ["journey_legs"] = legs, ["journey_text"] = active is null ? "" : Describe(active),
            ["leg_index"] = _sim.LegIndex, ["leg_days_elapsed"] = _sim.LegDaysElapsed, ["log"] = string.Join("\n", _notes) };
    }

    private string CityName(string id) => _sim.Rules.Cities[id].Name;

    private string Describe(Journey journey) =>
        $"{string.Join(" → ", journey.Legs.Select(leg => CityName(leg.B)).Prepend(CityName(journey.Legs[0].A)))} · {journey.TotalDays}일";
    private void Note(string text)
    {
        _notes.Enqueue($"[{_sim.Day + 1}일차] {text}");
        if (_notes.Count > 4) _notes.Dequeue();
    }
}
