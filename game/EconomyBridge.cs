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
        var changed = _sim.AdvanceTime(delta * _speed / _sim.Rules.Time.RealSecondsPerGameDayAuto);
        var events = _sim.DrainEvents();
        if (!changed && events.Count == 0) return;
        if (traveling && _sim.Destination is null) Note($"{CityName(_sim.CityId)} 도착");
        foreach (var e in events) NoteEvent(e);
        if (_sim.Bankrupt) _speed = 0;
        EmitSignal(SignalName.Changed);
    }

    public void SetSpeed(int speed)
    {
        if (speed is not (0 or 1 or 3 or 5 or 60)) return;
        _speed = speed;
        EmitSignal(SignalName.Changed);
    }

    public void TravelTo(string city, bool directOnly)
    {
        var rerouting = _sim.ActiveJourney is not null;
        var accepted = directOnly ? _sim.BeginDirectTravel(city) : rerouting ? _sim.ChangeDestination(city) : _sim.BeginTravel(city);
        if (!accepted) return;
        if (_sim.ActiveJourney is { } active)
            Note($"{(rerouting ? "목적지 변경" : "출발")}: {Describe(active)}");
        else
            Note($"{CityName(_sim.CityId)} 도착");
        EmitSignal(SignalName.Changed);
    }

    private void NoteEvent(SimEvent e)
    {
        switch (e.Kind)
        {
            case "forced_food": Note($"{CityName(e.City)}: 식량 부족분 곡물 {e.Units}개 강제 구매 · {e.Amount:F2}"); break;
            case "inn_food": Note($"{CityName(e.City)} 여관: 곡물 시장이 없어 식사 {e.Units}끼니 · {e.Amount:F2} (곡물 기준가 ×{_sim.Rules.Supply.InnMultiplier})"); break;
            case "hungry": Note("식량이 떨어졌습니다. 다음 곡물 시장까지 이동속도 -50%"); break;
            case "bankrupt": Note($"파산했습니다. 현금 마이너스가 {_sim.Rules.Finance.BankruptcyNegativeDays}일 이어졌습니다."); break;
        }
    }

    public void Purchase(string kind, string id)
    {
        var offer = _sim.Offers().FirstOrDefault(o => o.Kind == kind && o.Id == id);
        var result = _sim.Purchase(kind, id);
        if (result == PurchaseFailure.None && offer is not null) Note($"{offer.Label} · {offer.Price:F0}");
        EmitSignal(SignalName.Changed);
    }

    private string PurchaseReason(PurchaseFailure f) => f switch
    {
        PurchaseFailure.InTransit => "이동 중에는 살 수 없습니다.",
        PurchaseFailure.NegativeCash => "마이너스(대출) 상태에서는 교역만 할 수 있습니다.",
        PurchaseFailure.NoCash => "사고 나면 소지금이 마이너스가 됩니다.",
        PurchaseFailure.NoHorses => "끌 말이 부족합니다.",
        PurchaseFailure.HorseLimit => $"말은 최대 {_sim.Rules.Transport.MaxHorses}마리까지 보유할 수 있습니다.",
        PurchaseFailure.Owned => "이미 가지고 있습니다.",
        PurchaseFailure.Bankrupt => "파산했습니다.",
        _ => ""
    };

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
                TradeFailure.Bankrupt => "파산했습니다.",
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
            var preview = RoutePreview(id);
            if (preview.Length > 0) previews[id] = preview;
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
                legs.Add(new GDict { ["a"] = leg.A, ["b"] = leg.B, ["days"] = leg.Days, ["start"] = leg.StartFraction });
        var monthDays = rules.Time.GameDaysPerMonth;
        var monthIndex = _sim.Day / monthDays;
        return new GDict { ["city_id"] = _sim.CityId, ["place"] = local ? CityName(_sim.CityId) : $"{CityName(_sim.CityId)} → {CityName(_sim.Destination!)} 이동 중 · { _sim.TravelDaysLeft}일 남음",
            ["day"] = _sim.Day, ["date"] = $"{monthIndex / 12 + 1}년 {monthIndex % 12 + 1}월 {_sim.Day % monthDays + 1}일",
            ["cash"] = (double)_sim.Cash, ["cash_text"] = $"{_sim.Cash:F2}", ["cargo"] = _sim.CargoCount,
            ["capacity"] = _sim.Capacity, ["speed"] = _speed, ["traveling"] = !local,
            ["goods"] = goods, ["routes"] = routes, ["memory"] = memory, ["roads"] = roads,
            ["destination"] = _sim.Destination ?? "", ["travel_days_left"] = _sim.TravelDaysLeft,
            ["previews"] = previews, ["journey_legs"] = legs, ["journey_text"] = active is null ? "" : Describe(active),
            ["remaining_text"] = active is not null && active.Legs[0].StartOffset > 0
                ? $"{_sim.TravelDaysLeft}" : $"{_sim.TravelDaysLeft}",
            ["leg_index"] = _sim.LegIndex, ["leg_days_elapsed"] = (int)Math.Floor(_sim.LegDaysElapsed),
            ["leg_progress"] = active is null || active.Legs[_sim.LegIndex].Days <= 0 ? 0 : _sim.LegDaysElapsed / active.Legs[_sim.LegIndex].Days,
            ["log"] = string.Join("\n", _notes), ["party"] = PartyText(), ["finance"] = FinanceText(),
            ["finance_alert"] = _sim.Cash < 0 || _sim.Hungry || _sim.Bankrupt, ["offers"] = OffersArray(local) };
    }

    private string CityName(string id) => _sim.Rules.Cities[id].Name;

    private string PartyText()
    {
        var t = _sim.Rules.Transport;
        var horses = string.Join(", ", _sim.Horses.GroupBy(h => h).Select(g => $"{t.Breeds[g.Key].Name} {g.Count()}"));
        var hunger = _sim.Hungry ? $"  ·  굶주림(이동 -50%, 부족 {_sim.HungerDebt})" : "";
        return $"일행: 사람 {_sim.People} · 말 {_sim.Horses.Count}({horses}) · {_sim.CurrentVehicle.Name}  |  " +
               $"식량 {_sim.FoodCarried}개 (월 {_sim.FoodPerMonth}개 소비){hunger}";
    }

    private string FinanceText()
    {
        if (_sim.Bankrupt) return "파산";
        var upkeep = $"월 유지비 {_sim.UpkeepPerMonth:F0}";
        if (_sim.Cash >= 0 && _sim.NegativeDays == 0) return upkeep;
        var limit = _sim.Rules.Finance.BankruptcyNegativeDays;
        return $"{upkeep}  |  대출 이자 월 {_sim.MonthlyInterestRate:P0} · 마이너스 {_sim.NegativeDays}/{limit}일";
    }

    private GArray OffersArray(bool local)
    {
        var list = new GArray();
        if (!local) return list;
        foreach (var o in _sim.Offers())
            list.Add(new GDict { ["kind"] = o.Kind, ["id"] = o.Id, ["label"] = $"{o.Label} · {o.Price:F0}",
                ["allowed"] = o.Allowed, ["reason"] = PurchaseReason(o.Failure) });
        return list;
    }

    private static string DaysText(double days) => $"{Math.Ceiling(days - 1e-9):0}일";

    public string RoutePreview(string city)
    {
        if (_sim.ActiveJourney is { } active)
        {
            if (city == active.Destination)
            {
                var remaining = active.Legs.Skip(_sim.LegIndex).Select(leg => CityName(leg.B)).Prepend("현재 위치");
                return $"{string.Join(" → ", remaining)} · {DaysText(_sim.RemainingDays)}";
            }
            return _sim.PreviewReroute(city) is { } plan ? Describe(plan, true) : "";
        }
        return _sim.FindRoute(city) is { } route
            ? $"{string.Join(" → ", route.Legs.Select(leg => CityName(leg.B)).Prepend(CityName(_sim.CityId)))} · {route.TotalDays}일"
            : "";
    }

    private string Describe(TravelPlan plan, bool fromRoad = false)
    {
        var start = fromRoad || plan.Legs[0].StartOffset > 0 ? "현재 위치" : CityName(plan.Legs[0].A);
        return $"{string.Join(" → ", plan.Legs.Select(leg => CityName(leg.B)).Prepend(start))} · {DaysText(plan.TotalDays)}";
    }
    private void Note(string text)
    {
        _notes.Enqueue($"[{_sim.Day + 1}일차] {text}");
        if (_notes.Count > 4) _notes.Dequeue();
    }
}
