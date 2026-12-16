using Muyeok.Core;
using System.Text.Json.Nodes;

static partial class WarChecks
{
    static void RangeTests(string file, Balance b)
    {
        var json = JsonNode.Parse(File.ReadAllText(file))!;
        bool Valid(string days)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "days.json");
            json["war_cycle"]!["gauge_threshold_days"] = JsonNode.Parse(days);
            File.WriteAllText(path, json.ToJsonString());
            try { Balance.Load(path); return true; }
            catch (InvalidDataException) { return false; }
        }
        Check(Valid("1.1000000000000000") && Valid("11e-1") && Valid("1.23456789012345"), "valid precision");
        foreach (var days in new[] { "1.100000000000001", "1.10000000000000000000001", "1100000000000001e-15", "1e-310", "1e-300", "1e305" })
            Check(!Valid(days), $"invalid or non-serializable T accepted: {days}");
        var bad = new Market(b);
        try { bad.RestoreRealmFood([new(South, 1.0000000001m)]); }
        catch (InvalidDataException)
        {
            Console.WriteLine("PASS raw T precision, finite opening limits and fractional save scale");
            return;
        }
        throw new InvalidDataException("excess food precision accepted");
    }
}
