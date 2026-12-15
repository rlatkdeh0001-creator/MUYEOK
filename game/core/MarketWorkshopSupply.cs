using System.Text.Json.Serialization;

namespace Muyeok.Core;

public sealed record WorkshopDelivery([property: JsonRequired] int Day, [property: JsonRequired] long Units);
public sealed record WorkshopSupplySave([property: JsonRequired] string City, [property: JsonRequired] string Good,
    [property: JsonRequired] int LastDay, [property: JsonRequired] bool Fulfilled, [property: JsonRequired] WorkshopDelivery[] Recent);

public sealed partial class Market
{
    // City rebuilds replace stockpiles. Delivery history belongs to the market, keyed by city and input.
    private readonly Dictionary<(string City, string Good), DeliveryHistory> _deliveries = new();
    // Neither the event clock (disabled in quiet worlds) nor the optional batch clock counts every market day.
    private int _supplyDay;

    private sealed class DeliveryHistory
    {
        internal int LastDay;
        internal bool Fulfilled;
        internal readonly List<WorkshopDelivery> Recent = new();
    }

    internal void RecordWorkshopDelivery(string city, string good, int units)
    {
        if (_balance.WorkshopNpcSupply is not { } rules || units <= 0) return;
        var key = (city, good);
        if (!_deliveries.TryGetValue(key, out var h)) _deliveries.Add(key, h = new());
        h.LastDay = _supplyDay;
        if (h.Recent.Count > 0 && h.Recent[^1].Day == _supplyDay)
            h.Recent[^1] = new(_supplyDay, checked(h.Recent[^1].Units + units));
        else h.Recent.Add(new(_supplyDay, units));
        // A sale pauses imports immediately. Meeting demand locks in the fulfilled state until supply lapses.
        if (h.Recent.Sum(x => (double)x.Units) >= _inputs[key].Daily * rules.FulfillmentShare)
            h.Fulfilled = true;
    }

    private void AdvanceWorkshopSupply()
    {
        _supplyDay++;
        var rules = _balance.WorkshopNpcSupply!;
        foreach (var h in _deliveries.Values)
        {
            while (h.Recent.Count > 0 && _supplyDay - h.Recent[0].Day >= rules.SupplyDays)
                h.Recent.RemoveAt(0);
            if (_supplyDay - h.LastDay >= rules.ReviveDays) h.Fulfilled = false;
        }
    }

    private double WorkshopInflow(Stockpile s, WorkshopNpcRules rules, double flow, int span)
    {
        var ordinary = flow * rules.InflowMult;
        if (!_deliveries.TryGetValue((s.City, s.Good), out var h)) return ordinary;
        var sinceRevival = _supplyDay - h.LastDay - rules.ReviveDays;
        if (h.Fulfilled || sinceRevival < 0) return 0;
        // A batch crossing the resumption date must not pay back the paused days. Recovery is applied later.
        var eligible = Math.Min(span, sinceRevival + 1);
        var recovery = s.RecoverDays > 0 ? s.RecoverMult : 1;
        if (recovery <= 0) return 0;
        return Math.Min(ordinary / span, s.Daily * rules.ReviveShare / recovery) * eligible;
    }

    internal WorkshopSupplySave[]? ExportWorkshopSupply() => _deliveries.Count == 0 ? null :
        _deliveries.OrderBy(p => p.Key.City, StringComparer.Ordinal).ThenBy(p => p.Key.Good, StringComparer.Ordinal)
            .Select(p => new WorkshopSupplySave(p.Key.City, p.Key.Good, p.Value.LastDay,
                p.Value.Fulfilled, p.Value.Recent.ToArray())).ToArray();

    internal void RestoreWorkshopSupply(WorkshopSupplySave[]? saved, int day)
    {
        _supplyDay = day;
        if (saved is null) return; // Older v4 worlds have no recorded sales.
        if (_balance.WorkshopNpcSupply is not { } rules || saved.Length == 0)
            throw new InvalidDataException("Unexpected workshop supply");
        foreach (var row in saved)
        {
            if (row is null || !IsWorkshopInput(row.City, row.Good) || row.LastDay < 0 || row.LastDay > day ||
                row.Recent is null || (row.Fulfilled && day - row.LastDay >= rules.ReviveDays))
                throw new InvalidDataException("Invalid workshop supply");
            var h = new DeliveryHistory { LastDay = row.LastDay, Fulfilled = row.Fulfilled };
            var previous = -1;
            foreach (var sale in row.Recent)
            {
                if (sale is null || sale.Day <= previous || sale.Day > row.LastDay || day - sale.Day >= rules.SupplyDays ||
                    sale.Units <= 0 || sale.Units > long.MaxValue - int.MaxValue)
                    throw new InvalidDataException("Invalid workshop delivery");
                previous = sale.Day;
                h.Recent.Add(sale);
            }
            if ((day - row.LastDay < rules.SupplyDays && previous != row.LastDay) ||
                !_deliveries.TryAdd((row.City, row.Good), h))
                throw new InvalidDataException("Missing or duplicate workshop delivery");
        }
    }
}
