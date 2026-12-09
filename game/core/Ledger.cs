using System.Text.Json.Serialization;

namespace Muyeok.Core;

/// <summary>One line of a company's books. Money lines (buy, sell, horse, wagon, forced_food, inn_food, upkeep,
/// interest, rumor, debug) carry the change of cash in <see cref="Amount"/>. Notes move no cash: depart (Subject = where
/// to, Units = days), trip (Subject = where from, Units = days, Amount = cash after selling − cash before buying),
/// fight_won / fight_lost / fled (Subject = what it met, Units = goods won or lost) and bankrupt.
/// <see cref="Cash"/> is the balance after the line.</summary>
public sealed record LedgerEntry(int Day, string Kind, string City, string Subject, int Units, decimal Amount, decimal Cash)
{
    [JsonIgnore] public bool MovesCash => Ledger.IsMoney(Kind);
}

/// <summary>One year of a company's books: trips, sales, goods bought, horses and wagons bought, running costs (food
/// bought when starving, upkeep, debt interest, inn fees) and the change of cash over the year (Net).</summary>
public sealed record LedgerYear(int Year, int Trips, decimal Sales, decimal Purchases, decimal Caravan, decimal Costs,
    decimal Net, decimal EndCash);

public sealed record LedgerSave(decimal Opening, decimal Booked, List<LedgerEntry> Entries, List<LedgerYear> Years,
    LedgerYear Current, decimal YearStartCash, int Month, decimal MonthUpkeep, decimal MonthInterest);

/// <summary>
/// A company's books (user decision 2026-12-10: a rival trades like a person by simulation, and what it does must leave
/// a record). Every change of cash is booked when it happens; upkeep and debt interest, paid a little every day, become
/// one line a month. The latest lines are kept in detail (draft: 1,000); a summary of every year is kept for good.
/// Opening + Booked always equals the cash.
/// </summary>
public sealed class Ledger
{
    private static readonly HashSet<string> MoneyKinds = new(StringComparer.Ordinal)
        { "buy", "sell", "horse", "wagon", "forced_food", "inn_food", "upkeep", "interest", "rumor", "debug" };

    private readonly List<LedgerEntry> _entries = new();
    private readonly List<LedgerYear> _years = new();
    private readonly int _keep;
    private readonly int _monthDays;
    private int _month;
    private decimal _monthUpkeep, _monthInterest;

    public Ledger(decimal opening, int keep, int monthDays)
    {
        Opening = opening;
        _keep = Math.Max(10, keep);
        _monthDays = Math.Max(1, monthDays);
        YearStartCash = opening;
        Current = new LedgerYear(0, 0, 0, 0, 0, 0, 0, 0);
    }

    public static bool IsMoney(string kind) => MoneyKinds.Contains(kind);
    public decimal Opening { get; private set; }
    /// <summary>Every money line ever booked, also the ones no longer kept in detail.</summary>
    public decimal Booked { get; private set; }
    /// <summary>The latest lines, oldest first.</summary>
    public IReadOnlyList<LedgerEntry> Entries => _entries;
    /// <summary>Finished years, oldest first.</summary>
    public IReadOnlyList<LedgerYear> Years => _years;
    /// <summary>The running year so far (Net and EndCash are filled in when it ends).</summary>
    public LedgerYear Current { get; private set; }
    public decimal YearStartCash { get; private set; }

    /// <summary>A money line, booked right after the cash changed (<paramref name="cash"/> = balance after).</summary>
    public void Book(int day, string kind, string city, string subject, int units, decimal amount, decimal cash)
    {
        Roll(day, cash - amount);
        Booked += amount;
        Current = kind switch
        {
            "sell" => Current with { Sales = Current.Sales + amount },
            "buy" => Current with { Purchases = Current.Purchases - amount },
            "horse" or "wagon" => Current with { Caravan = Current.Caravan - amount },
            _ => Current with { Costs = Current.Costs - amount },
        };
        if (kind == "upkeep") { _monthUpkeep += amount; return; }
        if (kind == "interest") { _monthInterest += amount; return; }
        // Food bought meal by meal when starving: one line per day and place.
        if (kind is "forced_food" or "inn_food" && _entries.Count > 0 && _entries[^1] is { } last &&
            last.Day == day && last.Kind == kind && last.City == city && last.Subject == subject)
        {
            _entries[^1] = last with { Units = last.Units + units, Amount = last.Amount + amount, Cash = cash };
            return;
        }
        Add(new LedgerEntry(day, kind, city, subject, units, amount, cash));
    }

    /// <summary>A line that moves no cash (departure, trip result, fight, bankruptcy).</summary>
    public void Note(int day, string kind, string city, string subject, int units, decimal amount, decimal cash)
    {
        Roll(day, cash);
        if (kind == "trip") Current = Current with { Trips = Current.Trips + 1 };
        Add(new LedgerEntry(day, kind, city, subject, units, amount, cash));
    }

    /// <summary>Move the books on to <paramref name="day"/>: write last month's upkeep and interest lines and close the
    /// year when it has ended. <paramref name="cash"/> is the balance before anything booked on that day.</summary>
    public void Roll(int day, decimal cash)
    {
        var month = day / _monthDays;
        if (month == _month) return;
        var lastDay = (_month + 1) * _monthDays - 1;
        if (_monthUpkeep != 0) Add(new LedgerEntry(lastDay, "upkeep", "", "", 0, _monthUpkeep, cash));
        if (_monthInterest != 0) Add(new LedgerEntry(lastDay, "interest", "", "", 0, _monthInterest, cash));
        _monthUpkeep = 0;
        _monthInterest = 0;
        if (month / 12 != _month / 12)
        {
            _years.Add(Current with { Net = cash - YearStartCash, EndCash = cash });
            YearStartCash = cash;
            Current = new LedgerYear(month / 12, 0, 0, 0, 0, 0, 0, 0);
        }
        _month = month;
    }

    private void Add(LedgerEntry entry)
    {
        _entries.Add(entry);
        if (_entries.Count > _keep + _keep / 10) _entries.RemoveRange(0, _entries.Count - _keep);
    }

    public LedgerSave Save() => new(Opening, Booked, _entries.ToList(), _years.ToList(), Current, YearStartCash, _month,
        _monthUpkeep, _monthInterest);

    public static Ledger Load(LedgerSave s, int keep, int monthDays)
    {
        var ledger = new Ledger(s.Opening, keep, monthDays)
        {
            Booked = s.Booked, Current = s.Current, YearStartCash = s.YearStartCash,
            _month = s.Month, _monthUpkeep = s.MonthUpkeep, _monthInterest = s.MonthInterest,
        };
        ledger._entries.AddRange(s.Entries);
        ledger._years.AddRange(s.Years);
        return ledger;
    }
}
