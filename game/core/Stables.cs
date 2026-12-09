namespace Muyeok.Core;

/// <summary>Shared horse stock per city and breed. Every company (player or rival) buys from the same stock
/// (user decision 2026-12-04: if a rival buys it, the player cannot).</summary>
public sealed class Stables
{
    private readonly Dictionary<(string City, string Breed), (HorseStock Rule, int Stock, int Progress)> _stock = new();

    public Stables(TransportRules rules)
    {
        foreach (var (city, breeds) in rules.HorseStock)
            foreach (var (breed, rule) in breeds)
                _stock[(city, breed)] = (rule, rule.Stock, 0);
    }

    public IEnumerable<string> BreedsAt(string city) => _stock.Keys.Where(k => k.City == city).Select(k => k.Breed);
    public int Stock(string city, string breed) => _stock.TryGetValue((city, breed), out var s) ? s.Stock : 0;

    public bool Take(string city, string breed)
    {
        if (Stock(city, breed) <= 0) return false;
        var s = _stock[(city, breed)];
        _stock[(city, breed)] = (s.Rule, s.Stock - 1, s.Progress);
        return true;
    }

    public Dictionary<string, int[]> Export() =>
        _stock.ToDictionary(p => $"{p.Key.City}|{p.Key.Breed}", p => new[] { p.Value.Stock, p.Value.Progress });

    public void Import(Dictionary<string, int[]> state)
    {
        foreach (var (key, v) in state)
        {
            var parts = key.Split('|');
            if (_stock.TryGetValue((parts[0], parts[1]), out var s)) _stock[(parts[0], parts[1])] = (s.Rule, v[0], v[1]);
        }
    }

    public void AdvanceDay()
    {
        foreach (var key in _stock.Keys.ToList())
        {
            var (rule, stock, progress) = _stock[key];
            if (stock >= rule.Stock) { _stock[key] = (rule, stock, 0); continue; }
            progress++;
            if (progress >= rule.RestockDays) { stock++; progress = 0; }
            _stock[key] = (rule, stock, progress);
        }
    }
}
