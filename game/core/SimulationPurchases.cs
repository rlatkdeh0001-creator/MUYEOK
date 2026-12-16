namespace Muyeok.Core;

public sealed partial class Simulation
{
    private readonly record struct UnitPrice(decimal Cost, decimal Tax);
    private readonly List<UnitPrice> _purchase = new();
    private readonly List<(int Lot, int Unit)> _sale = new();
    private readonly Dictionary<string, int> _soldByOrigin = new();

    // Prices keep purchase order. Only the opt-in average-price experiment uses Range.
    // LossOk (capital or active event at purchase) belongs to the entire lot.
    private sealed class Lot(string good, string origin, int day, decimal cost, decimal tax = 0, bool lossOk = false)
    {
        public readonly string Good = good, Origin = origin;
        public readonly bool LossOk = lossOk;
        public int Day = day, Units = 1, Start;
        public decimal Cost = cost, Tax = tax;
        public UnitPrice[]? Prices;
        public BatchRange? Range;

        public UnitPrice Price(int index) => Prices is null ? new(Cost, Tax) : Prices[Start + index];

        public decimal AddCost(decimal running)
        {
            if (Prices is null) return running + (Units == 1 ? Cost : Cost * Units);
            // A subtotal can change decimal rounding when a foreign tariff is involved.
            for (var i = Start; i < Start + Units; i++) running += Prices[i].Cost;
            return running;
        }
    }

    private void StorePurchase(string city, string good, bool lossOk)
    {
        if (Rules.CargoMerge.Enabled)
        {
            foreach (var p in _purchase) AddUnit(new Lot(good, city, Day, p.Cost, p.Tax, lossOk));
            return;
        }
        var first = _purchase[0];
        _cargo.Add(new Lot(good, city, Day, first.Cost, first.Tax, lossOk)
        {
            Units = _purchase.Count, Prices = _purchase.Count > 1 ? _purchase.ToArray() : null
        });
    }

    // Observe actual household imports per company, including sales during a gauge freeze.
    internal event Action<string, int, bool>? FoodDelivered;

    private void SettleSale(string good, int publicUnits)
    {
        _soldByOrigin.Clear();
        var delivered = 0;
        // Count origins in first-appearance order. Workshops take the first sales.
        for (var i = 0; i < _sale.Count;)
        {
            var begin = i;
            var index = _sale[i].Lot;
            while (i < _sale.Count && _sale[i].Lot == index) i++;
            var lot = _cargo[index];
            _soldByOrigin[lot.Origin] = _soldByOrigin.GetValueOrDefault(lot.Origin) + (i - begin);
            if (lot.Origin != CityId) delivered += Math.Max(0, i - Math.Max(begin, _sale.Count - publicUnits));
            // Selection is ordered but not necessarily contiguous: preserve every skipped unit.
            if (lot.Prices is { } prices && i - begin < lot.Units)
            {
                var write = _sale[begin].Unit;
                var next = begin;
                for (var read = write; read < lot.Units; read++)
                {
                    if (next < i && _sale[next].Unit == read) { next++; continue; }
                    prices[lot.Start + write++] = prices[lot.Start + read];
                }
            }
            lot.Units -= i - begin;
        }
        _cargo.RemoveAll(static lot => lot.Units == 0);
        foreach (var (origin, count) in _soldByOrigin)
        {
            RecordMerit(good, origin, count);
            // Unlike food delivery, workshops and unrequested goods count in full.
            if (origin != CityId) Market.Roads.Progress?.Sale(CityId, good, count);
        }
        if (IsFood(good) && publicUnits > 0)
        {
            FoodGauge[CityId] = FoodGauge.GetValueOrDefault(CityId) + delivered;
            var credited = Market.DeliverFood(CityId, delivered);
            if (delivered > 0) FoodDelivered?.Invoke(CityId, delivered, credited);
        }
    }
}
