using System.Text.Json;
using System.Text.Json.Serialization;

namespace Muyeok.Core;

public sealed record TimeRules(int GameDaysPerMonth, int RealSecondsPerGameDayAuto);
public sealed record PlayerRules(decimal StartingCash, int CargoCapacity);
public sealed record PriceRules(double Elasticity, double MinRatio, double MaxRatio, int TargetDays,
    double BackgroundTradeRate, int WarmupDays, Dictionary<string, double>? ElasticityByClass = null)
{
    public double ForClass(string category) => ElasticityByClass?.GetValueOrDefault(category, Elasticity) ?? Elasticity;
}
public sealed record Good([property: JsonPropertyName("ko")] string Name, int Category,
    [property: JsonPropertyName("class")] string Class, double Base, int? ShelfLifeDays);
public sealed record City([property: JsonPropertyName("ko")] string Name,
    Dictionary<string, int> Prod, Dictionary<string, int> Cons);
public sealed record Route(string A, string B, int Days);
public sealed record FoodRule(string[] Classes);

public sealed record Balance(TimeRules Time, PlayerRules Player, PriceRules PriceModel,
    Dictionary<string, Good> Goods, Dictionary<string, City> Cities, FoodRule FoodRule,
    Route[] Routes)
{
    public static Balance Load(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(path));
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
        var balance = json.Deserialize<Balance>(options) ?? throw new InvalidDataException("Missing balance data");
        return balance with
        {
            Routes = json.RootElement.GetProperty("routes_game_days").EnumerateArray()
                .Select(r => new Route(r[0].GetString()!, r[1].GetString()!, r[2].GetInt32())).ToArray()
        };
    }
}
