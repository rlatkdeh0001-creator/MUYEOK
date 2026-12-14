namespace Muyeok.Core;

/// <summary>Shared horse stock per city and breed. Every company (player or rival) buys from the same stock
/// (user decision 2026-12-04: if a rival buys it, the player cannot).</summary>
public sealed class Stables
{
    private sealed class Stall(HorseStock rule)
    {
        public readonly HorseStock Rule = rule;
        public int Stock = rule.Stock, Progress;
    }
    private readonly Dictionary<(string City, string Breed), Stall> _stock = new();
    private readonly Dictionary<string, string[]> _breeds = new();

    public Stables(TransportRules rules)
    {
        foreach (var (city, breeds) in rules.HorseStock)
        {
            _breeds[city] = breeds.Keys.ToArray();
            foreach (var (breed, rule) in breeds)
                _stock[(city, breed)] = new(rule);
        }
    }

    public IEnumerable<string> BreedsAt(string city) => _breeds.GetValueOrDefault(city, Array.Empty<string>());
    public int Stock(string city, string breed) => _stock.TryGetValue((city, breed), out var s) ? s.Stock : 0;

    public bool Take(string city, string breed)
    {
        if (!_stock.TryGetValue((city, breed), out var s) || s.Stock <= 0) return false;
        s.Stock--;
        return true;
    }

    public Dictionary<string, int[]> Export() =>
        _stock.ToDictionary(p => $"{p.Key.City}|{p.Key.Breed}", p => new[] { p.Value.Stock, p.Value.Progress });

    public void Import(Dictionary<string, int[]> state)
    {
        foreach (var (key, v) in state)
        {
            var parts = key.Split('|');
            if (_stock.TryGetValue((parts[0], parts[1]), out var s)) (s.Stock, s.Progress) = (v[0], v[1]);
        }
    }

    public void AdvanceDay()
    {
        foreach (var s in _stock.Values)
        {
            if (s.Stock >= s.Rule.Stock) { if (s.Progress != 0) s.Progress = 0; continue; }
            if (++s.Progress >= s.Rule.RestockDays) { s.Stock++; s.Progress = 0; }
        }
    }
}
