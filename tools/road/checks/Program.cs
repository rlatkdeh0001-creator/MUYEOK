using Muyeok.Core;

// From repository root: dotnet run -c Debug --project tools/road/checks/Road.Tests.csproj -- .
if (args.Length != 1) throw new ArgumentException("Usage: Road.Tests <repository root>");
var path = Path.Combine(args[0], "balance-data", "p0_economy.json");
var live = Balance.Load(path);
var legacy = Balance.Load(Path.Combine(args[0], "game", "tests", "fixtures", "exp1-12.json"));
TierTests.Initial(live, path);
TierTests.ValidateInput(live, path);
TierTests.Network(live);
TierTests.Times(live);
TierTests.Routing(live);
TierTests.Auto(live);
TierTests.Rival(live);
TierTests.RivalChoice(live);
TierTests.Saves(live, legacy);
TierTests.InFlight(live);
TierTests.Direct(live);
TierTests.Replay(live);

// Original workshop and merit tests on live R1; the original synthetic routing fixture stays on EXP1.
WorkshopChecks.Paired(live);
RouteChecks.SaleDistance(live);
RouteChecks.Run(legacy);
WorkshopChecks.Yield(live);
