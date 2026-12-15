using Muyeok.Core;

// From repository root: dotnet run -c Debug --project tools/road/checks/Road.Tests.csproj -- .
if (args.Length != 1) throw new ArgumentException("Usage: Road.Tests <repository root>");
// The 51 original cases use 733b52c's survey (including the fixed 217 km leg).
var path = Path.Combine(args[0], "game", "tests", "fixtures", "road-28.json");
var live = Balance.Load(path);
var legacy = Balance.Load(Path.Combine(args[0], "game", "tests", "fixtures", "exp1-12.json"));
TierTests.Hints(live);
TierTests.Convoys(live);
TierTests.OpeningClocks(live);
TierTests.Opening(live);
TierTests.Inflow(live);
TierTests.Promotion(live);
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
// R1's no-upgrades invariant uses the exact R1 measurement input. Replay the same scenario
// with progression enabled separately, requiring every single change to be accounted for.
var r1 = Balance.Load(Path.Combine(args[0], "artifacts", "road-tiers-20261215", "r1-measure", "start.input.json"));
TierTests.Replay(r1);
TierTests.LegacyTurns(live, r1);
TierTests.ProgressReplay(live, r1, legacy);
TierTests.ProgressInput(live);
LogisticsTests.Run(live);
AdjacencyTests.Run(live);

// Original workshop and merit tests on live R1; the original synthetic routing fixture stays on EXP1.
WorkshopChecks.Paired(live);
RouteChecks.SaleDistance(live);
RouteChecks.Run(legacy);
WorkshopChecks.Yield(live);
