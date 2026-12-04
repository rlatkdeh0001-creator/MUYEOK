using System.Globalization;
using System.Text.RegularExpressions;
using Muyeok.Core;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Economy.Tests <repository root>");
    return 2;
}

var root = args[0];
var rules = Balance.Load(Path.Combine(root, "balance-data", "p0_economy.json"));
var market = new Market(rules);
var benchmark = File.ReadAllText(Path.Combine(root, "artifacts", "p0-econ-check-20261204b", "output.txt"));
var section = benchmark[benchmark.IndexOf("[2]", StringComparison.Ordinal)..benchmark.IndexOf("[3]", StringComparison.Ordinal)];
var expected = Regex.Matches(section, @"(?m)^\s{2}(?<city>\S+)\s+(?<good>.+?)\s+가격\s+(?<price>[\d.]+)");

if (expected.Count != 19 || market.Count != expected.Count)
    throw new Exception($"Expected 19 reference listings, got {expected.Count} reference and {market.Count} market listings");

foreach (Match row in expected)
{
    var city = rules.Cities.Single(x => x.Value.Name == row.Groups["city"].Value).Key;
    var good = rules.Goods.Single(x => x.Value.Name == row.Groups["good"].Value).Key;
    var reference = double.Parse(row.Groups["price"].Value, CultureInfo.InvariantCulture);
    var actual = market.Price(city, good);
    if (!(Math.Abs(actual - reference) <= 0.2))
        throw new Exception($"{city}/{good}: expected {reference:F1} ±0.2, got {actual:F4}");
}
Console.WriteLine($"PASS 01 Stable prices: {expected.Count} listings within ±0.2 of reference [2].");

var bulk = new Simulation(rules with { Player = new PlayerRules(10_000m, 200) }, "kornfeld");
var before = bulk.Market.Price("kornfeld", "grain");
var quote = bulk.Quote("grain", true, 200);
Require(bulk.Cash == 10_000m && bulk.Quantity("grain") == 0, "Preview mutated the player");
var purchase = bulk.Trade("grain", true, 200);
Require(purchase == quote && purchase.Units == 200 && bulk.Quantity("grain") == 200 &&
    bulk.Cash == 10_000m - purchase.Total, "200-grain quote and purchase disagree");
var after = bulk.Market.Price("kornfeld", "grain");
var change = (after / before - 1) * 100;
if (Math.Round(change, MidpointRounding.AwayFromZero) != 8)
    throw new Exception($"Kornfeld grain: expected +8% rounded as in reference [4], got {change:F4}%");
var singles = new Simulation(rules with { Player = new PlayerRules(10_000m, 200) }, "kornfeld");
decimal singleTotal = 0;
for (var i = 0; i < 200; i++) singleTotal += singles.Trade("grain", true, 1).Total;
Require(singleTotal == purchase.Total && purchase.Average > (decimal)before && purchase.Average < (decimal)after,
    "Bulk price must equal sequential individual fills");
Console.WriteLine($"PASS 02 Market impact: buying 200 Kornfeld grain changes price by +{change:F2}% (+8% rounded).");

var local = new Simulation(rules, "tiel");
var localBuy = local.Trade("grain", true, 1);
Require(localBuy.Total == (decimal)local.Market.Price("tiel", "grain"), "One unit must fill at the price of resulting stock");
var localSale = local.Trade("grain", false, 1);
Require(localSale.Total == (decimal)local.Market.Price("tiel", "grain"), "Sale must fill at the price of resulting stock");
Require(localSale.Units == 1 && localSale.Total < localBuy.Total, "Same-city food resale at a loss should succeed");
var food = new Simulation(rules, "tiel");
Require(food.Trade("grain", true, 1).Units == 1, "Food test setup failed");
food.AdvanceTime(0.5);
Require(food.BeginTravel("kornfeld"), "Travel setup failed");
Require(!food.Quote("grain", false, 1).Allowed, "Trading in transit must fail");
for (var i = 0; i < 4; i++) food.AdvanceDay();
Require(food.CityId == "kornfeld" && food.Day == 4, "Travel did not take four days");
var cash = food.Cash;
var cheap = food.Trade("grain", true, 1);
Require(cheap.Units == 1, "Second purchase failed");
var rejected = food.Trade("grain", false, 10);
Require(rejected.Units == 0 && food.Quantity("grain") == 2, "An exact order must not partially fill");
var eligible = food.Trade("grain", false, 0);
Require(eligible.Units == 1 && food.Quantity("grain") == 1, "Sell max must skip the older ineligible lot");
var stock = food.Market.Stock("kornfeld", "grain");
var balance = food.Cash;
var loss = food.Trade("grain", false, 1);
Require(loss.Failure == TradeFailure.Loss && loss.Units == 0 && food.Quantity("grain") == 1 &&
    food.Cash == balance && food.Market.Stock("kornfeld", "grain") == stock && cash > 0, "Away loss must not mutate state");
Console.WriteLine("PASS 03 Food loss: away sale blocked per lot; same-city exception and eligible-lot selection verified.");

var expiry = new Simulation(rules, "kornfeld");
var lifetime = rules.Goods["beer"].ShelfLifeDays!.Value;
Require(expiry.Trade("beer", true, 1).Units == 1, "Beer purchase failed");
for (var i = 1; i < lifetime; i++) expiry.AdvanceDay();
Require(expiry.DaysLeft("beer") == 1 && expiry.Quote("beer", false, 1).Allowed, "Must be tradable on the last fresh day");
expiry.AdvanceDay();
Require(expiry.DaysLeft("beer") == 0 && expiry.Trade("beer", false, 1).Failure == TradeFailure.Expired &&
    expiry.Quantity("beer") == 1, "Expired cargo must be retained and unsellable at the cutoff");
Require(expiry.Trade("beer", true, 1).Units == 1 && expiry.Trade("beer", false, 0).Units == 1 &&
    expiry.Quantity("beer") == 1 && expiry.DaysLeft("beer") == 0, "Fresh lot must still sell alongside expired cargo");
Console.WriteLine($"PASS 04 Expiration: day {lifetime - 1} tradable; day {lifetime} blocked; fresh mixed cargo tradable.");
foreach (var (cityId, city) in rules.Cities)
{
    var listed = city.Prod.Keys.Union(city.Cons.Keys).ToHashSet();
    var localMarket = new Simulation(rules, cityId);
    foreach (var good in rules.Goods.Keys)
    {
        Require(market.HasListing(cityId, good) == listed.Contains(good), $"Unexpected listing status for {cityId}/{good}");
        if (!listed.Contains(good))
        {
            Require(localMarket.Quote(good, true, 1).Failure == TradeFailure.NoListing, $"Unlisted buy: {cityId}/{good}");
            Require(localMarket.Quote(good, false, 1).Failure == TradeFailure.NoListing, $"Unlisted sell: {cityId}/{good}");
            Require(!localMarket.LastSeen[cityId].Prices.ContainsKey(good), $"Unlisted memory: {cityId}/{good}");
        }
    }
}
Require(!market.HasListing("eisenburg", "salt"), "Eisenburg must not trade salt");
Console.WriteLine("PASS 05 City listings: all city/item pairs match JSON; unlisted orders and price memory excluded.");
var trip = new Simulation(rules, "kornfeld");
var shortest = trip.FindRoute("eisenburg");
Require(shortest is not null && shortest.TotalDays == 10 &&
    shortest.Legs.Select(leg => leg.B).Prepend("kornfeld").SequenceEqual(new[] { "kornfeld", "tiel", "eisenburg" }),
    "Expected Kornfeld → Tiel → Eisenburg in ten days");
Require(!trip.Connections().Any(r => r.City == "eisenburg") && !trip.BeginDirectTravel("eisenburg"),
    "Eisenburg must not appear as a direct route");
Require(trip.FindRoute("missing") is null && !trip.BeginTravel("kornfeld"), "Invalid destination accepted");
trip.Market.RemoveStock("tiel", "grain", 10);
trip.AdvanceTime(0.5);
Require(trip.BeginTravel("eisenburg"), "Could not start the ten-day route");
trip.AdvanceTime(3.5);
Require(trip.Day == 4 && !trip.LastSeen.ContainsKey("tiel"), "Tiel observed before passing it");
var passPrice = trip.Market.Price("tiel", "grain");
trip.AdvanceTime(0.5);
Require(trip.LastSeen["tiel"].Day == 4 && trip.LastSeen["tiel"].Prices["grain"] == passPrice &&
    trip.Destination == "eisenburg" && trip.TravelDaysLeft == 6 && trip.CityId == "kornfeld" &&
    trip.Trade("grain", true, 1).Failure == TradeFailure.InTransit && !trip.BeginTravel("tiel"),
    "Tiel should be observed without stopping or enabling trade");
trip.AdvanceTime(5.5);
Require(trip.Day == 10 && trip.Destination == "eisenburg", "Fractional departure shortened the route");
trip.AdvanceTime(0.5);
Require(trip.Day == 10 && trip.CityId == "eisenburg" && trip.Destination is null && trip.TravelDaysLeft == 0 &&
    trip.LastSeen["eisenburg"].Day == 10 && trip.LastSeen["tiel"].Day == 4 &&
    trip.LastSeen["tiel"].Prices["grain"] == passPrice && trip.Market.Price("tiel", "grain") != passPrice,
    "Arrival or frozen pass-through prices are incorrect");
var batchTrip = new Simulation(rules, "kornfeld");
Require(batchTrip.BeginTravel("eisenburg"), "Could not start batched route");
batchTrip.AdvanceTime(12);
Require(batchTrip.Day == 12 && batchTrip.CityId == "eisenburg" && batchTrip.LastSeen["tiel"].Day == 4,
    "Large time steps must record the middle city on its pass-through day");
Console.WriteLine("PASS 06 Shortest route: Kornfeld → Tiel → Eisenburg (10 days); Tiel prices recorded on day 4 without stopping.");
var forward = new Simulation(rules, "kornfeld");
Require(forward.BeginTravel("eisenburg"), "Forward reroute setup failed");
forward.AdvanceTime(2);
Require(forward.PreviewReroute("tiel")?.TotalDays == 2 && forward.ChangeDestination("tiel"), "Remaining leg to Tiel should take two days");
forward.AdvanceTime(1.5);
Require(forward.Destination == "tiel", "Rerouted trip arrived early");
forward.AdvanceTime(0.5);
Require(forward.Day == 4 && forward.CityId == "tiel" && forward.Destination is null, "Forward reroute must arrive on day 4");

var reverse = new Simulation(rules, "kornfeld");
Require(reverse.BeginTravel("eisenburg"), "Reverse reroute setup failed");
reverse.AdvanceTime(6);
Require(reverse.PreviewReroute("tiel")?.TotalDays is double reverseDays && Math.Abs(reverseDays - 2) < 1e-9 &&
    reverse.ChangeDestination("tiel"), "Backtracking from the second leg should take two days");
reverse.AdvanceTime(1.5);
Require(reverse.Destination == "tiel" && reverse.LastSeen["tiel"].Day == 4, "Backtracking must not teleport or record prices early");
reverse.AdvanceTime(0.5);
Require(reverse.Day == 8 && reverse.CityId == "tiel" && reverse.Destination is null && reverse.LastSeen["tiel"].Day == 8,
    "Backtracking must arrive on day 8 and refresh Tiel prices");

var fractional = new Simulation(rules, "kornfeld");
Require(fractional.BeginTravel("eisenburg"), "Fractional reroute setup failed");
fractional.AdvanceTime(1.25);
Require(fractional.ChangeDestination("kornfeld"), "Could not turn back to the origin");
fractional.AdvanceTime(0.5);
Require(fractional.PreviewReroute("eisenburg")?.TotalDays == 9.25 && fractional.ChangeDestination("eisenburg"),
    "A second reroute must preserve the fractional position after reversing");
fractional.AdvanceTime(9.25);
Require(fractional.Day == 11 && fractional.CityId == "eisenburg", "Repeated fractional reroute arrival is incorrect");
Console.WriteLine("PASS 07 Mid-route reroute: forward to Tiel on day 4, turn back on day 6 and arrive day 8; repeated fractional rerouting preserves position.");
return 0;

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
