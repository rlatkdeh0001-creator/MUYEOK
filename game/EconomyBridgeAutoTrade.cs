using Godot;
using Muyeok.Core;
using GDict = Godot.Collections.Dictionary;
using GArray = Godot.Collections.Array<Godot.Collections.Dictionary>;

public partial class EconomyBridge
{
    private bool _autoTradeNotice;

    public void DismissAutoTradeNotice()
    {
        _autoTradeNotice = false;
    }

    private void HandleAutoTradeEvent(SimEvent ev)
    {
        if (ev.Kind != "auto_trade_unlocked") return;
        _autoTradeNotice = true;
        Note("자동 교역이 열렸어요");
    }

    public GDict AutoRouteData()
    {
        var data = new GDict();
        if (_rules.AutoTrade is not { } rules) return data;
        var modes = new GArray();
        foreach (var m in rules.Modes) modes.Add(new GDict { ["id"] = m.Id, ["name"] = m.Name });
        var priorities = new GArray();
        foreach (var p in rules.Priorities) priorities.Add(new GDict { ["id"] = p.Id, ["name"] = p.Name });
        var cities = new GArray();
        foreach (var (id, city) in _rules.Cities) cities.Add(new GDict { ["id"] = id, ["name"] = city.Name });
        var goods = new GArray();
        foreach (var (id, good) in _rules.Goods) goods.Add(new GDict { ["id"] = id, ["name"] = good.Name });
        var stops = new GArray();
        foreach (var stop in _sim.AutoStops)
        {
            var priority = new GDict();
            foreach (var (id, value) in stop.Priority) priority[id] = value;
            var orders = new GDict();
            foreach (var (id, order) in stop.Orders) orders[id] = new GDict { ["buy"] = order.Buy, ["sell"] = order.Sell };
            stops.Add(new GDict { ["city"] = stop.City, ["name"] = CityName(stop.City), ["priority"] = priority, ["orders"] = orders });
        }
        data["modes"] = modes;
        data["priorities"] = priorities;
        data["default_priority"] = rules.DefaultPriority;
        data["mode"] = _sim.AutoMode;
        data["cities"] = cities;
        data["goods"] = goods;
        data["stops"] = stops;
        data["running"] = _sim.AutoTradeRunning;
        data["traveling"] = _sim.ActiveJourney is not null;
        data["cursor"] = _sim.AutoCursor;
        data["min_stops"] = rules.MinStops;
        return data;
    }

    public bool AutoCanBuy(string city, string good) => _sim.Market.CanBuy(city, good);

    public bool AutoEditStops(string action, int index, string city)
    {
        var stops = _sim.AutoStops.ToList();
        if (action == "add")
        {
            if (!_rules.Cities.ContainsKey(city)) return false;
            stops.Add(new AutoStop(city, new(), new()));
        }
        else
        {
            if (index < 0 || index >= stops.Count) return false;
            if (action == "remove") stops.RemoveAt(index);
            else
            {
                var to = action == "up" ? index - 1 : action == "down" ? index + 1 : -1;
                if (to < 0 || to >= stops.Count) return false;
                (stops[index], stops[to]) = (stops[to], stops[index]);
            }
        }
        return _sim.ConfigureAutoTrade(_sim.AutoMode, stops);
    }

    public bool AutoEditMode(int direction)
    {
        if (_rules.AutoTrade is not { } rules) return false;
        var at = Array.FindIndex(rules.Modes, mode => mode.Id == _sim.AutoMode);
        var next = Math.Clamp(at + Math.Sign(direction), 0, rules.Modes.Length - 1);
        return _sim.ConfigureAutoTrade(rules.Modes[next].Id, _sim.AutoStops);
    }

    public bool AutoEditPriority(int stopIndex, string good, int direction)
    {
        var stops = _sim.AutoStops;
        if (_rules.AutoTrade is not { } rules || stopIndex < 0 || stopIndex >= stops.Count || !_rules.Goods.ContainsKey(good)) return false;
        var priority = stops[stopIndex].Priority;
        var at = Array.FindIndex(rules.Priorities, p => p.Id == priority.GetValueOrDefault(good, rules.DefaultPriority));
        var next = Math.Clamp(at - Math.Sign(direction), 0, rules.Priorities.Length - 1);
        priority[good] = rules.Priorities[next].Id;
        return _sim.ConfigureAutoTrade(_sim.AutoMode, stops);
    }

    public bool AutoEditOrder(int stopIndex, string good, int buy, int sell)
    {
        var stops = _sim.AutoStops;
        if (stopIndex < 0 || stopIndex >= stops.Count || !_rules.Goods.ContainsKey(good) || buy < 0 || sell < -1) return false;
        if (buy == 0 && sell == 0) stops[stopIndex].Orders.Remove(good);
        else stops[stopIndex].Orders[good] = new AutoOrder(buy, sell);
        return _sim.ConfigureAutoTrade(_sim.AutoMode, stops);
    }

    public bool ToggleAutoRoute()
    {
        if (_sim.AutoTradeRunning)
        {
            _sim.StopAutoTrade();
            Note("자동 교역을 멈췄습니다. 이동 중이면 현재 목적지로 계속 갑니다.");
        }
        else
        {
            if (!_sim.StartAutoTrade()) return false;
            Note($"자동 교역 출발: {CityName(_sim.Destination!)} 방면");
        }
        EmitSignal(SignalName.Changed);
        return true;
    }

    public string AutoBookText()
    {
        var lines = new List<string> { $"완료 {_sim.AutoLaps}바퀴 · {Money(_sim.AutoTotal)}" };
        foreach (var (city, money) in _sim.AutoCityTotals) lines.Add($"  {CityName(city)} · {Money(money)}");
        if (_sim.AutoBook.Count == 0) lines.Add("아직 끝낸 바퀴가 없습니다.");
        foreach (var lap in _sim.AutoBook.Reverse())
        {
            lines.Add($"\n{lap.Number}번째 바퀴 · {lap.Day + 1}일째 · 순손익 {lap.Net:+#,0.00;-#,0.00;0}");
            foreach (var (city, money) in lap.Cities) lines.Add($"  {CityName(city)} · {Money(money)}");
        }
        return string.Join("\n", lines);
    }

    private static string Money(RouteMoney money) => $"매출 {money.Sales:N2} · 매입 {money.Purchases:N2} · 식량 {money.Food:N2} · 순손익 {money.Net:+#,0.00;-#,0.00;0}";
}
