namespace Muyeok.Core;

public sealed partial class Simulation
{
    // Only opted-in caravans average prices. Never merge different loss exemptions, or extend
    // the permitted price/date range by comparing a new unit to a moving average.
    private void AddUnit(Lot incoming)
    {
        var rules = Rules.CargoMerge;
        if (rules.Enabled)
        {
            for (var i = _cargo.Count - 1; i >= 0; i--)
            {
                var lot = _cargo[i];
                if (lot.Good != incoming.Good || lot.Origin != incoming.Origin || lot.LossOk != incoming.LossOk) continue;
                var first = Math.Min(lot.Day, incoming.Day);
                var last = Math.Max(lot.Range?.LastDay ?? lot.Day, incoming.Day);
                if ((long)last - first > rules.MaxDayGap) continue;
                var low = Math.Min(lot.Range?.Low ?? lot.Cost, incoming.Cost);
                var high = Math.Max(lot.Range?.High ?? lot.Cost, incoming.Cost);
                if (high - low > low * rules.PriceTolerance) continue;
                var n = lot.Units;
                lot.Range ??= new BatchRange();
                (lot.Range.Low, lot.Range.High, lot.Range.LastDay) = (low, high, last);
                lot.Day = first;
                lot.Cost = (lot.Cost * n + incoming.Cost) / (n + 1);
                lot.Tax = (lot.Tax * n + incoming.Tax) / (n + 1);
                lot.Units++;
                return;
            }
        }
        _cargo.Add(incoming);
    }

    private sealed class BatchRange
    {
        public decimal Low, High;
        public int LastDay;
    }

    private List<SaveLot> SaveCargo()
    {
        var saved = new List<SaveLot>(CargoBatches);
        foreach (var l in _cargo)
        {
            if (l.Range is { } r)
            {
                saved.Add(new(l.Good, l.Origin, l.Day, l.Cost, l.Tax, l.LossOk, new(l.Units, r.Low, r.High, r.LastDay)));
                continue;
            }
            for (var i = 0; i < l.Units; i++)
            {
                var p = l.Price(i);
                saved.Add(new(l.Good, l.Origin, l.Day, p.Cost, p.Tax, l.LossOk));
            }
        }
        return saved;
    }

    private void RestoreCargo(List<SaveLot> saved)
    {
        _cargo.Clear();
        for (var i = 0; i < saved.Count; i++)
        {
            var l = saved[i];
            var lot = new Lot(l.Good, l.Origin, l.Day, l.Cost, l.Tax, l.LossOk);
            if (l.Batch is null && !Rules.CargoMerge.Enabled)
            {
                var start = i;
                while (i + 1 < saved.Count)
                {
                    var next = saved[i + 1];
                    if (next.Batch != null || next.Good != l.Good || next.Origin != l.Origin || next.Day != l.Day || next.LossOk != l.LossOk) break;
                    i++;
                }
                lot.Units = i - start + 1;
                if (lot.Units > 1)
                {
                    lot.Prices = new UnitPrice[lot.Units];
                    for (var k = 0; k < lot.Units; k++) lot.Prices[k] = new(saved[start + k].Cost, saved[start + k].Tax);
                }
                _cargo.Add(lot);
                continue;
            }
            if (l.Batch is not { } b) { AddUnit(lot); continue; }
            if (b.Units <= 0 || b.Low > b.High || b.LastDay < l.Day || b.Units > Capacity - CargoCount)
                throw new InvalidDataException("Invalid saved cargo batch");
            if (Rules.CargoMerge.Enabled)
            {
                lot.Units = b.Units;
                lot.Range = new BatchRange { Low = b.Low, High = b.High, LastDay = b.LastDay };
                _cargo.Add(lot);
            }
            else
            {
                // Switching off cannot undo averaging, but it must preserve every unit.
                lot.Units = b.Units;
                lot.Prices = Enumerable.Repeat(new UnitPrice(l.Cost, l.Tax), b.Units).ToArray();
                _cargo.Add(lot);
            }
        }
    }

    private void RemoveUnits(int index, int units, int offset = 0)
    {
        var lot = _cargo[index];
        if (units == lot.Units) { _cargo.RemoveAt(index); return; }
        if (lot.Prices is { } p)
        {
            if (offset == 0) lot.Start += units;
            else Array.Copy(p, lot.Start + offset + units, p, lot.Start + offset, lot.Units - offset - units);
        }
        lot.Units -= units;
    }

    private void DropRandomUnit()
    {
        var index = (int)(NextRandom() * CargoCount);
        for (var i = 0; i < _cargo.Count; i++)
        {
            if (index < _cargo[i].Units) { RemoveUnits(i, 1, index); return; }
            index -= _cargo[i].Units;
        }
    }
}
