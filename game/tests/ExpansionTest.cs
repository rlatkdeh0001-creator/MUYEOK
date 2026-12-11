using System.Text.Json;
using Muyeok.Core;

internal static class ExpansionTest
{
    public static void RejectObsoleteSave(Balance rules)
    {
        var fresh = new Simulation(rules, "kornfeld", 271);
        var state = JsonSerializer.Deserialize<SaveData>(fresh.Save())!;
        // Check even a version-2 save from an unchanged city: its stock and cargo belong to the old economy.
        var legacy = JsonSerializer.Serialize(state with { Version = 2, Cash = 1m, Day = 270 });
        try
        {
            Simulation.Load(rules, legacy);
            throw new Exception("The expansion must reject version 2, even from a city that kept its ID");
        }
        catch (InvalidDataException e) when (e.Message.Contains("save version 2", StringComparison.Ordinal)) { }
        if (Simulation.Load(rules, fresh.Save()).Save() != fresh.Save())
            throw new Exception("The new save version must round-trip exactly");
        Console.WriteLine("PASS 38 Expansion save: reject v2 before applying old world state; current saves round-trip.");
    }
}
