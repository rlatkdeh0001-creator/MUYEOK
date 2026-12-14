namespace Muyeok.Core;

public sealed partial class Market
{
    // Keep the ordered dictionaries for rebuilding, RNG iteration and serialization. Hot
    // paths resolve a city and a stable goods index to the very same stockpile objects.
    private readonly record struct Listing(Stockpile? Producer, Stockpile? Target, bool Requested);
    private sealed record CityMarket(Listing[] Goods, string[] Available, string[] Food);
    private readonly Dictionary<string, int> _goodIndex = new();
    private readonly Dictionary<string, CityMarket> _markets = new();
    internal int SupplierRevision { get; private set; }

    private void IndexCity(string city)
    {
        var entries = new Listing[_goodIndex.Count];
        var available = new List<string>();
        var food = new List<string>();
        foreach (var (id, good) in _balance.Goods)
        {
            var producer = _producers.GetValueOrDefault((city, id));
            var buyer = _inputs.GetValueOrDefault((city, id));
            if (buyer is null && _balance.Population.GroupOf(id) is { } group)
                buyer = _pools.GetValueOrDefault((city, group));
            entries[_goodIndex[id]] = new(producer, buyer ?? producer ?? _side.GetValueOrDefault((city, id)), buyer != null);
            if (producer == null) continue;
            available.Add(id);
            if (_balance.FoodRule.Classes.Contains(good.Class)) food.Add(id);
        }
        if (!_markets.TryGetValue(city, out var old) || (old.Food.Length == 0) != (food.Count == 0)) SupplierRevision++;
        _markets[city] = new(entries, available.ToArray(), food.ToArray());
    }

    internal ReadOnlySpan<string> Available(string city) => _markets[city].Available;
    internal ReadOnlySpan<string> FoodForSale(string city) => _markets[city].Food;
    internal bool WantsImport(string city, string good) => _markets[city].Goods[_goodIndex[good]] is { Requested: true, Producer: null };
}
