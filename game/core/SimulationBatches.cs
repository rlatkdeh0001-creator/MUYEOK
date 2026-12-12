namespace Muyeok.Core;

public sealed partial class Simulation
{
    // Only opted-in caravans compress inventory. Never merge different loss exemptions, or extend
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

    private static SaveLot SaveCargoLot(Lot lot) => new(lot.Good, lot.Origin, lot.Day, lot.Cost, lot.Tax, lot.LossOk,
        lot.Range is { } range ? new SaveBatch(lot.Units, range.Low, range.High, range.LastDay) : null);

    private void RestoreCargo(List<SaveLot> saved)
    {
        _cargo.Clear();
        foreach (var l in saved)
        {
            var lot = new Lot(l.Good, l.Origin, l.Day, l.Cost, l.Tax, l.LossOk);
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
                for (var i = 0; i < b.Units; i++) _cargo.Add(new Lot(l.Good, l.Origin, l.Day, l.Cost, l.Tax, l.LossOk));
            }
        }
    }

    private void RemoveUnits(int index, int units)
    {
        var lot = _cargo[index];
        if (units == lot.Units) _cargo.RemoveAt(index);
        else lot.Units -= units;
    }

    private void DropRandomUnit()
    {
        var index = (int)(NextRandom() * CargoCount);
        if (!Rules.CargoMerge.Enabled) { _cargo.RemoveAt(index); return; }
        for (var i = 0; i < _cargo.Count; i++)
        {
            if (index < _cargo[i].Units) { RemoveUnits(i, 1); return; }
            index -= _cargo[i].Units;
        }
    }
}
