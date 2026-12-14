using Muyeok.Core;

if (args.Length != 1) throw new ArgumentException("Usage: Empire.Tests <repository root>");
var path = Path.Combine(args[0], "balance-data", "p0_economy.json");
var live = Balance.Load(path);
var legacy = Balance.Load(Path.Combine(args[0], "game", "tests", "fixtures", "exp1-12.json"));
WorkshopChecks.Paired(live);
RouteChecks.SaleDistance(live);
TierChecks.Run(live, path, legacy);
RouteChecks.Run(legacy);
WorkshopChecks.Yield(live);
