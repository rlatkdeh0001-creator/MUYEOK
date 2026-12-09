using System.Globalization;
using System.Text.RegularExpressions;
using Muyeok.Core;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Economy.Tests <repository root>");
    return 2;
}

var root = args[0];
var live = Balance.Load(Path.Combine(root, "balance-data", "p0_economy.json"));
// Tests 01–15 check the supply model against the hand-calculated reference, so daily price noise and national
// events are switched off there. Test 16 checks noise and events with the live data.
var rules = live with { PriceModel = live.PriceModel with { Noise = null, NationalEvents = null } };
var market = new Market(rules);
var benchmark = File.ReadAllText(Path.Combine(root, "artifacts", "p0-econ-check-20261204m", "output.txt"));
var section = benchmark[benchmark.IndexOf("[2]", StringComparison.Ordinal)..benchmark.IndexOf("[3]", StringComparison.Ordinal)];
var expected = Regex.Matches(section, @"(?m)^\s{2}(?<city>\S+)\s+(?<good>.+?)\s+가격\s+(?<price>[\d.]+)");

// Listing count follows the data: goods the city produces + goods of the need groups it asks for (P1d).
HashSet<string> Listed(City c) => c.Prod.Where(p => p.Value > 0).Select(p => p.Key)
    .Union(rules.Population.Needs(c).Keys.SelectMany(n => rules.Population.NeedGroups[n].Goods)).ToHashSet();
var dataListings = rules.Cities.Values.Sum(c => Listed(c).Count);
if (expected.Count != dataListings || market.Count != expected.Count)
    throw new Exception($"Expected {dataListings} reference listings, got {expected.Count} reference and {market.Count} market listings");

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
var refBulk = int.Parse(Regex.Match(benchmark, @"코른펠트 곡물 200개 구매 -> \+(?<p>\d+)%").Groups["p"].Value);
if (Math.Round(change, MidpointRounding.AwayFromZero) != refBulk)
    throw new Exception($"Kornfeld grain: expected +{refBulk}% rounded as in reference [4], got {change:F4}%");
var singles = new Simulation(rules with { Player = new PlayerRules(10_000m, 200) }, "kornfeld");
decimal singleTotal = 0;
for (var i = 0; i < 200; i++) singleTotal += singles.Trade("grain", true, 1).Total;
Require(singleTotal == purchase.Total && purchase.Average > (decimal)before && purchase.Average < (decimal)after,
    "Bulk price must equal sequential individual fills");
Console.WriteLine($"PASS 02 Market impact: buying 200 Kornfeld grain changes price by +{change:F2}% (+{refBulk}% rounded, reference [4]).");

var local = new Simulation(rules, "tiel");
var localBuy = local.Trade("grain", true, 1);
Require(localBuy.Total == (decimal)local.Market.Price("tiel", "grain"), "One unit must fill at the price of resulting stock");
var localSale = local.Trade("grain", false, 1);
Require(Math.Abs(localSale.Total - (decimal)local.Market.SellPrice("tiel", "grain")) < 0.0001m, "Sale must fill at the sell price of the resulting stock");
Require(localSale.Units == 1 && localSale.Total < localBuy.Total, "Same-city food resale at a loss should succeed");
// One-horse party: this check is about exact orders, not about how much a 5-horse start party eats on the road.
var oneHorse = rules with { Player = rules.Player with { StartParty = new StartParty(new[] { "normal" }, 0) } };
var food = new Simulation(oneHorse, "tiel");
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
    var listed = Listed(city);
    var localMarket = new Simulation(rules, cityId);
    foreach (var good in rules.Goods.Keys)
    {
        Require(market.HasListing(cityId, good) == listed.Contains(good), $"Unexpected listing status for {cityId}/{good}");
        // A city only sells what it produces (user decision 2026-12-04).
        if (listed.Contains(good) && city.Prod.GetValueOrDefault(good) <= 0)
            Require(localMarket.Quote(good, true, 1).Failure == TradeFailure.NotSold, $"Consumer-only goods must not be sold by the city: {cityId}/{good}");
        if (!listed.Contains(good))
        {
            Require(localMarket.Quote(good, true, 1).Failure == TradeFailure.NoListing, $"Unlisted buy: {cityId}/{good}");
            // Unrequested goods can be sold (only cheaper) but not bought (user decision 2026-12-04).
            Require(market.IsSellOnly(cityId, good) && localMarket.Quote(good, false, 1).Failure == TradeFailure.NoCargo,
                $"Unrequested sell should be open: {cityId}/{good}");
            Require(!localMarket.LastSeen[cityId].Prices.ContainsKey(good), $"Unlisted memory: {cityId}/{good}");
        }
    }
}
Require(!market.HasListing("kornfeld", "sword"), "Kornfeld (1,000) must not ask for category 3 (무기류 from 10,000)");
Require(rules.Cities.Keys.All(c => market.HasListing(c, "grain")), "Every city asks for 식료품, grain included");
// Selling a sword in Kornfeld (not asked for) is allowed but cheaper than in Tiel, which asks for 무기류.
var swordTrader = new Simulation(rules with { Player = rules.Player with { StartingCash = 10_000m } }, "eisenburg");
swordTrader.Trade("sword", true, 5);
swordTrader.BeginTravel("kornfeld");
swordTrader.AdvanceTime(30);
var unrequested = swordTrader.Quote("sword", false, 5);
var requestedSword = (decimal)swordTrader.Market.SellPrice("tiel", "sword");
Require(swordTrader.CityId == "kornfeld" && unrequested.Allowed && unrequested.Average < requestedSword * 0.75m &&
    swordTrader.Quote("sword", true, 1).Failure == TradeFailure.NoListing, "Unrequested swords sell cheaper and cannot be bought");
Console.WriteLine($"PASS 05 City listings: produced goods + asked need groups match JSON; unrequested goods sell only (sword in Kornfeld {unrequested.Average:F2} vs Tiel {requestedSword:F2}); consumer-only goods not sold by the city; buying unlisted and price memory excluded.");
// Route tests (06, 07) isolate travel timing from food consumption.
// Encounters are random; tests that only check routes, supply or merit switch them off (P1b, test 13 covers them).
var calm = rules with { Encounters = rules.Encounters with { ChancePerDay = new() } };
var routeRules = calm with { Supply = rules.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 } };
var trip = new Simulation(routeRules, "kornfeld");
var shortest = trip.FindRoute("eisenburg");
Require(shortest is not null && shortest.TotalKm == 250 &&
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
var batchTrip = new Simulation(routeRules, "kornfeld");
Require(batchTrip.BeginTravel("eisenburg"), "Could not start batched route");
batchTrip.AdvanceTime(12);
Require(batchTrip.Day == 12 && batchTrip.CityId == "eisenburg" && batchTrip.LastSeen["tiel"].Day == 4,
    "Large time steps must record the middle city on its pass-through day");
Console.WriteLine("PASS 06 Shortest route: Kornfeld → Tiel → Eisenburg (10 days); Tiel prices recorded on day 4 without stopping.");
var forward = new Simulation(routeRules, "kornfeld");
Require(forward.BeginTravel("eisenburg"), "Forward reroute setup failed");
forward.AdvanceTime(2);
Require(forward.PreviewReroute("tiel")?.TotalKm == 50 && forward.ChangeDestination("tiel"), "Remaining leg to Tiel should take two days");
forward.AdvanceTime(1.5);
Require(forward.Destination == "tiel", "Rerouted trip arrived early");
forward.AdvanceTime(0.5);
Require(forward.Day == 4 && forward.CityId == "tiel" && forward.Destination is null, "Forward reroute must arrive on day 4");

var reverse = new Simulation(routeRules, "kornfeld");
Require(reverse.BeginTravel("eisenburg"), "Reverse reroute setup failed");
reverse.AdvanceTime(6);
Require(reverse.PreviewReroute("tiel")?.TotalKm is double reverseKm && Math.Abs(reverseKm - 50) < 1e-9 &&
    reverse.ChangeDestination("tiel"), "Backtracking from the second leg should take two days");
reverse.AdvanceTime(1.5);
Require(reverse.Destination == "tiel" && reverse.LastSeen["tiel"].Day == 4, "Backtracking must not teleport or record prices early");
reverse.AdvanceTime(0.5);
Require(reverse.Day == 8 && reverse.CityId == "tiel" && reverse.Destination is null && reverse.LastSeen["tiel"].Day == 8,
    "Backtracking must arrive on day 8 and refresh Tiel prices");

var fractional = new Simulation(routeRules, "kornfeld");
Require(fractional.BeginTravel("eisenburg"), "Fractional reroute setup failed");
fractional.AdvanceTime(1.25);
Require(fractional.ChangeDestination("kornfeld"), "Could not turn back to the origin");
fractional.AdvanceTime(0.5);
Require(fractional.PreviewReroute("eisenburg")?.TotalKm == 231.25 && fractional.ChangeDestination("eisenburg"),
    "A second reroute must preserve the fractional position after reversing");
fractional.AdvanceTime(9.25);
Require(fractional.Day == 11 && fractional.CityId == "eisenburg", "Repeated fractional reroute arrival is incorrect");
Console.WriteLine("PASS 07 Mid-route reroute: forward to Tiel on day 4, turn back on day 6 and arrive day 8; repeated fractional rerouting preserves position.");

// ── 08 finance: credit trade, purchase lock, interest, bankruptcy, reset ──────────────
var debtor = new Simulation(rules, "tiel");
var credit = debtor.Trade("cloth", true, 20);
Require(credit.Units == 20 && debtor.Cash < 0, "Goods must be purchasable on unlimited credit");
Require(debtor.Offers().All(o => o.Failure == PurchaseFailure.NegativeCash) && debtor.Offers().Count > 0 &&
    debtor.Purchase("horse", "normal") == PurchaseFailure.NegativeCash, "Only trade is allowed while cash is negative");
var startDebt = debtor.Cash;
for (var i = 0; i < 30; i++) debtor.AdvanceDay();
Require(debtor.NegativeDays == 30 && debtor.MonthlyInterestRate == 0.04m && debtor.Cash < startDebt,
    "Interest must accrue and step up after a month");
for (var i = 0; i < 329; i++) debtor.AdvanceDay();
Require(!debtor.Bankrupt && debtor.NegativeDays == 359, "Bankrupt too early");
debtor.AdvanceDay();
Require(debtor.Bankrupt && debtor.Trade("cloth", false, 1).Failure == TradeFailure.Bankrupt && !debtor.AdvanceTime(5),
    "360 negative days must bankrupt and freeze the company");
var recover = new Simulation(rules, "tiel");
recover.Trade("cloth", true, 20);
for (var i = 0; i < 10; i++) recover.AdvanceDay();
Require(recover.Trade("cloth", false, 20).Units == 20 && recover.Cash > 0, "Recovery sale failed");
for (var i = 0; i < 29; i++) recover.AdvanceDay();
Require(recover.NegativeDays == 10, "Counter must not reset before 30 positive days");
recover.AdvanceDay();
Require(recover.NegativeDays == 0, "Counter must reset after 30 consecutive positive days");
Console.WriteLine("PASS 08 Finance: credit trade only, purchases locked while negative, interest 3%→4%, bankruptcy on day 360, reset after 30 positive days.");

// ── 09 supply: eat carried food, forced purchase, hunger slows travel ─────────────────
var eater = new Simulation(rules, "kornfeld");
// Start party since 2026-12-04: 1 person + 5 horses = 1 + 5 × 2 = 11 food per month.
Require(eater.FoodPerMonth == 11, "Start party must eat 11 food per month");
eater.Trade("grain", true, 11);
var eaterCash = eater.Cash;
for (var i = 0; i < 30; i++) eater.AdvanceDay();
Require(eater.Quantity("grain") == 0 && !eater.DrainEvents().Any(e => e.Kind == "forced_food"), "Carried food must be eaten first");
eater.AdvanceTime(10);
Require(eater.DrainEvents().Any(e => e.Kind == "forced_food" && e.Units == 1) && !eater.Hungry,
    "Without food in a grain city one unit is bought automatically");
var starving = new Simulation(calm with { Supply = rules.Supply with { PerPersonMonth = 30, PerHorseMonth = 0 } }, "kornfeld");
Require(starving.BeginTravel("tiel"), "Hunger travel setup failed");
starving.AdvanceTime(3);
Require(starving.Hungry && starving.HungerDebt == 3 && starving.Destination == "tiel", "Hunger must start on the road");
starving.AdvanceTime(4);
var forced = starving.DrainEvents().Where(e => e.Kind == "forced_food").ToList();
Require(starving.Day == 7 && starving.CityId == "tiel" && !starving.Hungry && starving.HungerDebt == 0 &&
    forced.Count == 1 && forced[0].Units == 7, "Hungry travel must take 7 days (−50%) and force-buy the 7 missing grain");
// Grenzstadt requests grain but does not grow it, so it never sells grain: the inn charges 3× (user decision 2026-12-04).
var border = new Simulation(calm with { Supply = rules.Supply with { PerPersonMonth = 30, PerHorseMonth = 0 } }, "grenzstadt");
var borderCash = border.Cash;
border.AdvanceDay();
var inn = border.DrainEvents().Where(e => e.Kind == "inn_food").ToList();
Require(!border.Hungry && border.HungerDebt == 0 && inn.Count == 1 && inn[0].Units == 1 && inn[0].Amount == 30m &&
    border.Cash == borderCash - 30m - border.UpkeepPerMonth / 30m, "No grain market: inn meal must cost grain base 10 × 3");
Console.WriteLine("PASS 09 Supply: carried food eaten first, forced grain at any price, hungry 4-day road takes 7 days, a city that does not grow grain → inn meal at 3× grain base (30).");

// ── 10 transport: buy breeds by tier, one wagon per 4 horses, shared finite stock ─────
var rich = rules with { Player = rules.Player with { StartingCash = 200_000m } };
var stable = new Simulation(rich, "tiel");
// Capacity plan B (user decision 2026-12-04): normal 4, bred 7, purebred 10, wagon 10; start with 5 normal horses.
// Horses, camels and wagons cost no money per month: animals live on food (user decision 2026-12-04).
Require(stable.Horses.Count == 5 && stable.Capacity == 20 && stable.FoodPerMonth == 11 && stable.UpkeepPerMonth == 0,
    "Start party: 5 normal horses × 4 = 20, food 1 + 5 × 2, no money upkeep");
Require(rich.Transport.Breeds["normal"].Price == 500m && rich.Transport.Breeds["bred"].Price == 1_200m &&
    rich.Transport.Breeds["purebred"].Price == 3_000m && rich.Transport.Breeds["camel"].Price == 1_000m &&
    rich.Transport.Wagon.Price == 2_000m && rich.Transport.Wagon.Cargo == 10, "Prices 500 / 1,200 / 3,000, camel 1,000, wagon 2,000 for 10");
Require(stable.Purchase("horse", "normal") == PurchaseFailure.None && stable.Capacity == 24, "Sixth normal horse carries 4");
Require(stable.Purchase("horse", "bred") == PurchaseFailure.None && stable.Capacity == 31, "Bred horse is bought directly and carries 7");
Require(stable.Purchase("horse", "purebred") == PurchaseFailure.None && stable.Capacity == 41, "Purebred is bought directly and carries 10");
var lone = new Simulation(rich with { Player = rich.Player with { StartParty = new StartParty(new[] { "normal" }, 0) } }, "tiel");
Require(lone.Purchase("wagon", "wagon") == PurchaseFailure.NoHorses, "A wagon needs 4 horses");
Require(stable.Horses.Count == 8 && stable.Purchase("wagon", "wagon") == PurchaseFailure.None &&
    stable.Wagons == 1 && stable.Capacity == 51 && stable.TravelRate == 0.9, "8 horses + 1 wagon: 10 + 41 = 51, wagon speed ×0.9");
Require(stable.Purchase("wagon", "wagon") == PurchaseFailure.None && stable.Capacity == 61 &&
    stable.Purchase("wagon", "wagon") == PurchaseFailure.NoHorses, "8 horses pull 2 wagons; the third needs 12 horses");
Require(stable.Purchase("horse", "purebred") == PurchaseFailure.SoldOut, "Tiel has only one purebred in stock");
var rival = new Simulation(rich, "tiel");
while (rival.Stables.Take("tiel", "bred")) { }
Require(rival.Purchase("horse", "bred") == PurchaseFailure.SoldOut, "Stock taken by another company must be unavailable");
for (var i = 0; i < 20; i++) rival.AdvanceDay();
Require(rival.Stables.Stock("tiel", "bred") == 1 && rival.Purchase("horse", "bred") == PurchaseFailure.None,
    "Bred stock restocks one horse every 20 days");
Require(new Simulation(rich, "kornfeld").Offers().All(o => o.Id is "normal" or "wagon"), "Kornfeld sells only normal horses");
Require(rich.Cities.Keys.All(c => new Simulation(rich, c).Offers().All(o => o.Id != "fantasy")), "Fantasy horses cannot be bought anywhere");
var wagonRules = rich with { Player = rich.Player with { StartParty = new StartParty(new[] { "normal", "normal", "normal", "normal" }, 1) } };
var wagon = new Simulation(wagonRules, "eisenburg");
Require(wagon.BeginTravel("grenzstadt") && wagon.TravelDaysLeft == 10, $"Wagon on the 6-day mountain road must take 10 days (×0.9×0.7), got {wagon.TravelDaysLeft}");
var camel = rich.Transport.Breeds["camel"]; var normalHorse = rich.Transport.Breeds["normal"];
Require(camel.Pack == normalHorse.Pack && camel.UpkeepMonth == normalHorse.UpkeepMonth && camel.Price == normalHorse.Price * 2,
    "Camel must equal a normal horse except for double price");
var camelParty = new Simulation(rich with { Player = rich.Player with { StartParty = new StartParty(new[] { "camel", "camel", "camel", "normal" }, 0) } }, "tiel");
Require(camelParty.Capacity == 16 && camelParty.FoodPerMonth == 9 && camelParty.Purchase("wagon", "wagon") == PurchaseFailure.None && camelParty.Capacity == 26,
    "Camels carry 4, eat 2 and pull wagons like normal horses");
Console.WriteLine("PASS 10 Transport: plan B breeds 4/7/10, start 5 normal horses = 20, 8 horses + 2 wagons = 61, 3rd wagon needs 12 horses, purebred sold out, rival-taken stock restocks in 20 days, no fantasy horse, wagon mountain road 6→10 days, camel = normal horse at 2× price (1000).");

// ── 11 merit: only carried goods count, by distance ───────────────────────────────────
var merit = new Simulation(routeRules, "kornfeld");
merit.Trade("grain", true, 10);
merit.Trade("grain", false, 5);
Require(merit.SkillXp.Count == 0 && merit.Invest.Count == 0, "Same-city resale must give no merit");
// Destination is Salzbrueck (125 km): since P1d Tiel grows grain itself and pays at most 90% of its own price.
merit.BeginTravel("salzbrueck");
merit.AdvanceTime(5);
Require(merit.Trade("grain", false, 5).Units == 5, "Carried grain sale failed");
Require(Math.Abs(merit.SkillXp["식료품"] - 50) < 1e-9 && Math.Abs(merit.Invest["salzbrueck"] - 35) < 1e-9 &&
    Math.Abs(merit.Invest["kornfeld"] - 15) < 1e-9 && merit.FoodGauge["salzbrueck"] == 5 && merit.FoodGauge["kornfeld"] == 0,
    "Merit must be qty × base × km/125 with a 70/30 invest split");
Console.WriteLine("PASS 11 Merit: same-city resale 0; 5 grain carried 125 km → skill 50, invest Salzbrueck 35 / Kornfeld 15, food gauge +5.");

// ── 12 market depth and NPC flow ──────────────────────────────────────────────────────
var depth = new Market(rules);
var hide0 = depth.Price("tiel", "monster");
depth.AddStock("tiel", "monster", 20);
var drop = 1 - depth.Price("tiel", "monster") / hide0;
// Market depth follows market_scale; the expected drop is read from reference [6] (×2 scale on 2026-12-04: ~7% → ~4%).
var refDrop = int.Parse(Regex.Match(benchmark, @"티엘\s+마물 가죽\s+[\d.]+ ->\s+[\d.]+\s+-(?<p>\d+)%").Groups["p"].Value) / 100.0;
Require(Math.Abs(drop - refDrop) < 0.01, $"Selling 20 hides in Tiel should drop ~{refDrop:P0} (reference [6]), got {drop:P1}");
var flow = new Market(rules);
Require(Math.Abs(flow.FlowRate("tiel") - 0.08) < 1e-12, "Default flow must be the base rate");
flow.SetRoadState("tiel", "kornfeld", "blocked");
flow.SetRoadState("tiel", "salzbrueck", "blocked");
flow.SetRoadState("tiel", "eisenburg", "blocked");
flow.SetRoadState("tiel", "tamast", "blocked");
// Tiel has 5 roads since P1b (Tamast); 4 of 5 blocked → 0.08 × 1/5.
Require(Math.Abs(flow.FlowRate("tiel") - 0.016) < 1e-12, "Four of five roads blocked must give 0.016");
flow.SetWarState("tiel", "war_front");
Require(Math.Abs(flow.FlowRate("tiel") - 0.0048) < 1e-12, "War front multiplies the flow by 0.3");
Console.WriteLine($"PASS 12 Market depth & flow: 20 hides in Tiel −{drop:P1} (reference −{refDrop:P0}); Tiel flow 0.08 → 0.016 with 4/5 roads blocked → 0.0048 at war front.");
// ── 13 P1b: manual travel, encounters, desert, foreign trade, offline ──────────────────
// Manual driving doubles the distance per world day.
var manual = new Simulation(routeRules, "kornfeld");
manual.BeginTravel("tiel");
Require(manual.SetManual(true) && manual.TravelDaysLeft == 2, "Manual driving must halve the 4-day road");
manual.AdvanceTime(2);
Require(manual.CityId == "tiel" && manual.Destination is null && manual.Day == 2 && !manual.Manual,
    "Manual trip Kornfeld → Tiel must arrive on day 2 and switch manual off");
Require(!manual.SetManual(true), "Manual needs an active journey");

// Desert: camels speed up the Tiel–Tamast road by +1% each, capped at 50.
// The desert-cap check isolates the size penalty (checked separately below).
var noSize = routeRules with { Travel = routeRules.Travel with { SizePenalty = routeRules.Travel.SizePenalty with { PenaltyPerExtra = 0 } } };
var camelRules = noSize with { Player = noSize.Player with { StartParty = new StartParty(Enumerable.Repeat("camel", 60).ToArray(), 0) } };
var caravan = new Simulation(camelRules, "tiel");
Require(Math.Abs(caravan.DesertBonus - 0.5) < 1e-12, "60 camels must cap the desert bonus at +50%");
caravan.BeginTravel("tamast");
Require(caravan.TravelDaysLeft == 4 && Math.Abs(caravan.TravelRate - 1.5) < 1e-12, "6-day desert road at ×1.5 must take 4 days");
var tenCamels = new Simulation(noSize with { Player = noSize.Player with { StartParty = new StartParty(Enumerable.Repeat("camel", 10).ToArray(), 0) } }, "tiel");
tenCamels.BeginTravel("kornfeld");
Require(Math.Abs(tenCamels.DesertBonus - 0.1) < 1e-12 && tenCamels.TravelRate == 1.0, "Camel bonus applies only on desert roads");

// Foreign city: customs on both buy and sell, camels for sale.
var foreign = new Simulation(routeRules, "tamast");
var spiceQuote = foreign.Quote("spice", true, 1);
var spiceRaw = (decimal)foreign.Market.PriceAt("tamast", "spice", foreign.Market.Stock("tamast", "spice") - 1);
Require(Math.Abs(spiceQuote.Total - spiceRaw * (1 + rules.ForeignTrade.Tariff)) < 0.0001m, "Buying in a foreign city must add customs");
Require(foreign.Offers().Any(o => o.Id == "camel" && o.Price == 1000m), "Tamast must sell camels at 1000");

// Encounters: deterministic RNG, waiting for the player's choice, avoidance by size.
var risky = rules with { Encounters = rules.Encounters with { ChancePerDay = new() { ["low"] = 1.0, ["mid"] = 1.0, ["high"] = 1.0 } } };
var ambush = new Simulation(risky, "kornfeld");
ambush.BeginTravel("tiel");
ambush.AdvanceTime(3);
Require(ambush.PendingEncounter is not null && ambush.Day == 1, "A certain encounter must stop the world on day 1");
var frozenDay = ambush.Day;
ambush.AdvanceTime(5);
Require(ambush.Day == frozenDay, "Time must wait while an encounter is pending");
Require(ambush.ResolveEncounter(false) && ambush.StallDays >= 1 && ambush.PendingEncounter is null, "Fleeing must cost travel days");
var bigRules = risky with { Player = risky.Player with { StartParty = new StartParty(Enumerable.Repeat("normal", 40).ToArray(), 0) } };
var big = new Simulation(bigRules, "kornfeld");
big.BeginTravel("tiel");
big.AdvanceTime(1);
var avoided = big.DrainEvents().Count(e => e.Kind == "monster_avoided");
Require(big.Power == 42 && (avoided == 1 || big.PendingEncounter?.Tier == "large"),
    "Power 42 ≥ 3 × medium (36): small and medium monsters must avoid the company");
var odds = new Simulation(rules, "kornfeld");
// Start party since 2026-12-04 (5 horses): power = 1 × 2 + 5 × 1 = 7.
Require(Math.Abs(odds.Power - 7) < 1e-12 && Math.Abs(odds.WinChance("small") - 7.0 / 11) < 1e-12, "Start power 7 vs small 4 → 7/11");

// Fight outcomes over many seeds: win rate tracks the formula.
var wins = 0; var fights = 0;
for (ulong seed = 1; seed <= 400; seed++)
{
    var s = new Simulation(risky, "kornfeld", seed);
    s.BeginTravel("tiel");
    s.AdvanceTime(1);
    if (s.PendingEncounter is not { Tier: "small" }) continue;
    s.ResolveEncounter(true);
    fights++;
    if (s.DrainEvents().Any(e => e.Kind == "fight_won")) wins++;
}
var rate = (double)wins / fights;
Require(fights > 100 && Math.Abs(rate - 7.0 / 11) < 0.1, $"Small-monster win rate {rate:P0} over {fights} fights should be near 64%");

// Offline: save, reload and catch up a whole real month (21,600 game days) with auto rules.
var saver = new Simulation(rules, "kornfeld", 77);
saver.Trade("grain", true, 10);
saver.BeginTravel("grenzstadt");
saver.AdvanceTime(2.5);
if (saver.PendingEncounter is not null) saver.ResolveEncounter(false);
var json = saver.Save();
var loaded = Simulation.Load(rules, json);
Require(loaded.Save() == json, "Save → load → save must round-trip exactly");
Require(loaded.Destination == saver.Destination && loaded.CargoCount == saver.CargoCount && loaded.Cash == saver.Cash &&
    loaded.TravelDaysLeft == saver.TravelDaysLeft, "Loaded state must match");
saver.AdvanceTime(30); loaded.AdvanceTime(30);
Require(saver.Save() == loaded.Save(), "A loaded game must continue identically (same RNG)");
var clock = System.Diagnostics.Stopwatch.StartNew();
var away = Simulation.Load(rules, json);
var report = away.CatchUp(21_600);
clock.Stop();
Require(report.Days == 21_600 && away.PendingEncounter is null && clock.Elapsed.TotalSeconds < 20,
    $"Offline month must finish (took {clock.Elapsed.TotalSeconds:F1}s)");
var richAway = new Simulation(rules with { Player = rules.Player with { StartingCash = 100_000_000m } }, "tiel");
var perf = System.Diagnostics.Stopwatch.StartNew();
var longReport = richAway.CatchUp(21_600);
perf.Stop();
Require(!longReport.Bankrupt && richAway.Day == 21_600 && perf.Elapsed.TotalSeconds < 30,
    $"Solvent offline month must simulate all 21,600 days (day {richAway.Day}, {perf.Elapsed.TotalSeconds:F1}s)");
Console.WriteLine($"PASS 13 P1b: manual ×2 (4→2 days), desert +50% cap (6→4 days), customs, encounters wait/avoid/fight ({rate:P0} of {fights} small fights won, formula 64%), save round-trip, offline month: idle 300-cash company bankrupt={report.Bankrupt} (cash {report.CashBefore:F0} → {report.CashAfter:F0}); solvent company 21,600 days in {perf.Elapsed.TotalSeconds:F2}s.");

// ── 14 P1c: distance in km, size penalty, customs 30% ─────────────────────────────────
Require(rules.Routes.Single(r => r.A == "tiel" && r.B == "kornfeld").Km == 100 && rules.Travel.BaseKmPerDay == 25,
    "Tiel–Kornfeld must be 100 km at 25 km/day (same 4 days as before)");
var hundred = new Simulation(rules with { Player = rules.Player with { StartingCash = 1_000_000m,
    StartParty = new StartParty(Enumerable.Repeat("normal", 99).ToArray(), 0) } }, "tiel");
Require(hundred.SizeMult == 1.0 && hundred.Purchase("horse", "normal") == PurchaseFailure.None && hundred.Animals == 100 &&
    hundred.SizeMult == 1.0, "Up to 100 animals: no size penalty");
Require(hundred.Purchase("horse", "normal") == PurchaseFailure.None && hundred.Animals == 101 && Math.Abs(hundred.SizeMult - 0.99) < 1e-12,
    "No hard cap: the 101st animal can be bought and costs −1% speed");
var over = new Simulation(routeRules with { Player = routeRules.Player with { StartParty = new StartParty(Enumerable.Repeat("normal", 110).ToArray(), 0) } }, "kornfeld");
over.BeginTravel("tiel");
Require(Math.Abs(over.SizeMult - 0.9) < 1e-12 && over.TravelDaysLeft == 5, "110 animals: 10 over 100 → ×0.90, 100 km takes 5 days");
var edge = new Simulation(rules with { Player = rules.Player with { StartingCash = 1_000_000m,
    StartParty = new StartParty(Enumerable.Repeat("normal", 198).ToArray(), 0) } }, "tiel");
Require(edge.MaxAnimals == 199 && edge.Purchase("horse", "normal") == PurchaseFailure.None && Math.Abs(edge.SizeMult - 0.01) < 1e-12,
    "Free 100 → speed reaches 1% at 199 animals");
Require(edge.Purchase("horse", "normal") == PurchaseFailure.HerdLimit && edge.Animals == 199, "No animal can be bought past the 1% point");
edge.SkillXp["식료품"] = 1500 * (Math.Pow(2, 3) - 1);     // Lv3
edge.SkillXp["섬유"] = 1500 * (Math.Pow(2, 10) - 1) + 1e9; // capped at Lv10
Require(edge.TradeLevel("식료품") == 3 && edge.TradeLevel("섬유") == 10 && edge.TotalTradeLevel == 13 &&
    edge.FreeAnimals == 165 && edge.MaxAnimals == 264 && Math.Abs(edge.SizeMult - 0.66) < 1e-12,
    "Trade levels: Lv3 + Lv10 = 13 → +5 each → free 165, max 264, 199 animals ×0.66");
Require(edge.Purchase("horse", "normal") == PurchaseFailure.None, "Higher trade level allows more animals");
var customs = new Simulation(routeRules, "tamast");
var cq = customs.Quote("spice", true, 1);
var craw = (decimal)customs.Market.PriceAt("tamast", "spice", customs.Market.Stock("tamast", "spice") - 1);
Require(Math.Abs(cq.Total - craw * 1.30m) < 0.0001m, "Customs must be 30%");
// Food loss is judged before customs (user decision 2026-12-04): Kornfeld grain sold abroad in Tamast.
var exporter = new Simulation(routeRules, "kornfeld");
exporter.Trade("grain", true, 5);
exporter.BeginTravel("tiel"); exporter.AdvanceTime(4);
exporter.BeginTravel("tamast"); exporter.AdvanceTime(6);
var tamRaw = (decimal)exporter.Market.PriceAt("tamast", "grain", exporter.Market.Stock("tamast", "grain") + 1);
Require(exporter.CityId == "tamast" && (tamRaw >= exporter.AverageCost("grain")) == exporter.Quote("grain", false, 1).Allowed &&
    tamRaw * 0.7m < exporter.AverageCost("grain"),
    "Selling Kornfeld grain in Tamast: customs push it below cost, but the loss rule ignores customs");
Console.WriteLine("PASS 14 P1c: roads in km (Tiel–Kornfeld 100 km, 25 km/day), no penalty up to 100, 101st → ×0.99, 110 → ×0.90 (5 days), 199 = 1% and no more buying, trade Lv 13 (+5 each) → free 165 / max 264, customs 30%, food loss judged before customs.");
// ── 15 Population market and need groups = GOODS classes (user decisions 2026-12-04) ──
var popMarket = new Market(rules);
Require(Math.Abs(rules.Population.MarketPop(10_000) - 10_000) < 1e-9 && Math.Abs(rules.Population.MarketPop(100_000) - 31_622.7766) < 0.001 &&
    Math.Abs(rules.Population.MarketPop(500_000) - 70_710.678) < 0.001, "Market population: linear to 10,000, then 100 × √P");
// One group's daily need: 100 at 100 people, 200 at 1,000, 300 at 10,000, smooth in between (user decision 2026-12-04).
Require(Math.Abs(popMarket.DailyNeed("grenzstadt", "식료품") - 100) < 1e-9 && Math.Abs(popMarket.DailyNeed("kornfeld", "식료품") - 200) < 1e-9 &&
    Math.Abs(popMarket.DailyNeed("kornfeld", "주류") - 100) < 1e-9 &&
    Math.Abs(rules.Population.GroupNeed(10_000, 100) - 300) < 1e-9 && Math.Abs(rules.Population.GroupNeed(10_000, 1_000) - 200) < 1e-9 &&
    Math.Abs(rules.Population.GroupNeed(10_000, 10_000) - 100) < 1e-9 &&
    rules.Population.GroupNeed(3_000, 100) > 200 && rules.Population.GroupNeed(3_000, 100) < 300,
    "Tab need: 100 when the category opens, +100 per tenfold population (10,000 city: 300 / 200 / 100), smooth in between");
Require(Math.Abs(popMarket.DailyProduction("kornfeld", "grain") - 1_100) < 1e-9, "Kornfeld (1,000) grain 1,100/day");
// Categories add up by population: 100 → category 1, 1,000 → 2, 10,000 → 3, 100,000 → 4 (luxury), 500,000 → nothing new.
string[] ClassesOf(params int[] cats) => rules.Goods.Values.Where(g => cats.Contains(g.Category)).Select(g => g.Class).Distinct().OrderBy(x => x).ToArray();
Require(popMarket.Needs("grenzstadt").OrderBy(x => x).SequenceEqual(ClassesOf(1)) &&
    popMarket.Needs("kornfeld").OrderBy(x => x).SequenceEqual(ClassesOf(1, 2)) &&
    popMarket.Needs("tiel").OrderBy(x => x).SequenceEqual(ClassesOf(1, 2, 3, 4)), "Need groups must follow GOODS categories by population");
var capital = new Market(rules with { Cities = new(rules.Cities) { ["tiel"] = rules.Cities["tiel"] with { Pop = 500_000 } } });
Require(capital.Needs("tiel").Count() == ClassesOf(1, 2, 3, 4).Length, "500,000 adds no new need group");
Require(rules.Population.GroupOf("cloth") == "직물" && rules.Goods["cloth"].Category == 2 && rules.Goods["monster"].Category == 2 &&
    popMarket.Needs("kornfeld").Contains("직물") && popMarket.Needs("kornfeld").Contains("섬유"), "섬유 and 직물 are category 2: needed from 1,000 people");
// Any good of a class fills the need: grain and sausage both feed Grenzstadt; they share one price pool.
var subst = new Market(rules);
var sausage0 = subst.SellPrice("grenzstadt", "sausage");
subst.AddStock("grenzstadt", "grain", 1_000);
Require(subst.SellPrice("grenzstadt", "sausage") < sausage0 * 0.9, "Selling grain must also lower what Grenzstadt pays for sausage (same 식료품 need)");
Require(popMarket.NeedFulfillment("kornfeld", "식료품") >= 0.999, "Kornfeld feeds itself");
foreach (var city in rules.Cities.Keys)
{
    var f = popMarket.Fulfillment(city);
    Require(f >= rules.Population.ShrinkBelow && f <= 1.0, $"NPC trade alone must keep {city} at or above 40% (got {f:P0})");
}
var pureConsumer = popMarket.Fulfillment("grenzstadt");
var feed = new Market(rules);
for (var day = 0; day < 60; day++)
{
    foreach (var need in feed.Needs("grenzstadt").ToList())
        feed.AddStock("grenzstadt", rules.Population.NeedGroups[need].Goods[0], (int)Math.Ceiling(feed.DailyNeed("grenzstadt", need)));
    feed.AdvanceDay();
}
Require(feed.Fulfillment("grenzstadt") > rules.Population.GrowAt, $"Supplying all of Grenzstadt's needs for 60 days must lift fulfillment above 70% (got {feed.Fulfillment("grenzstadt"):P0})");
Require(popMarket.CanBuy("tiel", "grain") && popMarket.BuyPrice("tiel", "grain") > popMarket.BuyPrice("kornfeld", "grain"), "Tiel sells grain at a higher price than Kornfeld");
Console.WriteLine($"PASS 15 Population: tab need 100 when opened +100 per tenfold (10,000 city 300/200/100), 섬유·직물 from 1,000, needs = GOODS tabs by category (100 → 1, 1,000 → 2, 10,000 → 3, 100,000 → 4), grain and sausage share 식료품, Kornfeld feeds itself, every city ≥ 40% on NPC trade (Grenzstadt {pureConsumer:P0}), all needs supplied 60 days → {feed.Fulfillment("grenzstadt"):P0}, Tiel grain {popMarket.BuyPrice("tiel", "grain"):F2} > Kornfeld {popMarket.BuyPrice("kornfeld", "grain"):F2}.");
// ── 16 Price bands, daily noise and national events (user decisions 2026-12-04) ───────
Require(live.Player.StartingCash == 500m, "Starting cash is 500");
var calmTiel = new Market(rules);
Require(Math.Abs(calmTiel.BuyPrice("tiel", "grain") - 20) < 0.5, $"The capital sells grain at about 20 (got {calmTiel.BuyPrice("tiel", "grain"):F2})");
// Bands: where the city sells, base −50%~+50%; where it buys, −50%~+100%. Noise never leaves them.
var noisy = new Market(live, 12345);
double kornLo = double.MaxValue, kornHi = 0, eisenLo = double.MaxValue, eisenHi = 0;
var moved = 0; var last = noisy.BuyPrice("kornfeld", "grain");
for (var day = 0; day < 3_600; day++)
{
    noisy.AdvanceDay();
    var k = noisy.BuyPrice("kornfeld", "grain"); var e = noisy.SellPrice("eisenburg", "grain");
    kornLo = Math.Min(kornLo, k); kornHi = Math.Max(kornHi, k); eisenLo = Math.Min(eisenLo, e); eisenHi = Math.Max(eisenHi, e);
    if (Math.Abs(k - last) > 1e-9) moved++;
    last = k;
}
Require(kornLo >= 5 - 1e-9 && kornHi <= 15 + 1e-9 && eisenLo >= 5 - 1e-9 && eisenHi <= 20 + 1e-9,
    $"Grain must stay in 5–15 where sold and 5–20 where bought (Kornfeld {kornLo:F1}–{kornHi:F1}, Eisenburg {eisenLo:F1}–{eisenHi:F1})");
Require(moved > 3_000, "Prices must move a little every day");
// Noise alone: usually about ±10%, never beyond ±40% (user decision 2026-12-04).
var noiseOnly = new Market(live with { PriceModel = live.PriceModel with { NationalEvents = null } }, 4242);
var devs = new List<double>();
for (var day = 0; day < 3_600; day++)
{
    noiseOnly.AdvanceDay();
    foreach (var c in new[] { "kornfeld", "tiel", "eisenburg" }) devs.Add(Math.Log(noiseOnly.Deviation(c, "grain")));
}
var noiseSd = Math.Sqrt(devs.Average(x => x * x));
var noiseMax = devs.Max(x => Math.Abs(Math.Exp(x) - 1));
Require(noiseSd > 0.07 && noiseSd < 0.13 && noiseMax <= 0.4 + 1e-9, $"Noise must be about ±10% and at most ±40% (sd {noiseSd:P1}, max {noiseMax:P1})");
// A harvest failure hits the whole country (every imperial city), never the desert.
var famine = new Market(rules);
var before16 = (k: famine.BuyPrice("kornfeld", "grain"), e: famine.SellPrice("eisenburg", "grain"), g: famine.SellPrice("grenzstadt", "grain"),
    t: famine.SellPrice("tamast", "grain"), s: famine.BuyPrice("kornfeld", "beer"));
var famineRules = rules with { PriceModel = rules.PriceModel with { NationalEvents = live.PriceModel.NationalEvents } };
famine = new Market(famineRules);
famine.StartEvent("tiel_empire", "harvest_failure", 90);
var famineKorn = famine.BuyPrice("kornfeld", "grain"); var famineEisen = famine.SellPrice("eisenburg", "grain");
Require(famine.BuyPrice("kornfeld", "grain") > before16.k * 1.3 && famine.BuyPrice("kornfeld", "grain") <= 15 + 1e-9 &&
    famine.SellPrice("eisenburg", "grain") > before16.e * 1.5 && famine.SellPrice("grenzstadt", "grain") > before16.g * 1.5 &&
    famine.SellPrice("eisenburg", "grain") <= 20 + 1e-9, "Harvest failure must raise grain in every imperial city, within the bands");
Require(Math.Abs(famine.SellPrice("tamast", "grain") - before16.t) < 1e-9 && Math.Abs(famine.BuyPrice("kornfeld", "beer") - before16.s) < 1e-9,
    "Harvest failure must not touch another country or other classes");
for (var day = 0; day < 90; day++) famine.AdvanceDay();
Require(!famine.ActiveEvents.ContainsKey(("tiel_empire", "harvest_failure")), "The event must end after its days");
// Random national events over 100 years: about chance_per_year per country.
var ev = live.PriceModel.NationalEvents!["harvest_failure"];
var years = new Market(live, 777); var starts = 0;
for (var day = 0; day < 36_000; day++) { years.AdvanceDay(); starts += years.StartedToday.Count; }
var famineExpected = 2 * 100 * ev.ChancePerYear;
Require(Math.Abs(ev.ChancePerYear - 0.10) < 1e-12 && ev.ChanceAfterWar == 0.5, "Famine: 10% a year, 50% the year after a war");
Require(starts > famineExpected * 0.4 && starts < famineExpected * 1.8, $"Harvest failures over 100 years × 2 countries: famineExpected about {famineExpected:F0}, got {starts}");
// A country at war this year → famine chance 50% next year.
var warYears = new Market(live with { PriceModel = live.PriceModel with { Noise = null } }, 31337);
var warStarts = 0; var peaceStarts = 0;
for (var day = 0; day < 36_000; day++)
{
    warYears.SetWarState("grenzstadt", "war_front");      // the empire is at war every year
    warYears.AdvanceDay();
    foreach (var (realm, _) in warYears.StartedToday) { if (realm == "tiel_empire") warStarts++; else peaceStarts++; }
}
Require(warYears.WarLastYear("tiel_empire") && !warYears.WarLastYear("south_desert") && warStarts > peaceStarts * 2.5,
    $"War must raise next year's famine chance (empire at war {warStarts}, desert at peace {peaceStarts} over 100 years)");
// Events are not written to the company log; the inn tells you for a drink.
var innSim = new Simulation(live with { PriceModel = live.PriceModel with { Noise = null } }, "kornfeld", 5);
innSim.Market.StartEvent("tiel_empire", "harvest_failure", 90);
innSim.AdvanceTime(3);
Require(!innSim.DrainEvents().Any(e => e.Kind.Contains("event")), "National events must not appear in the company log");
var innCash = innSim.Cash;
var heard = innSim.HearRumors();
Require(heard.Failure == RumorFailure.None && innSim.Cash == innCash - live.Rumors.Fee &&
    heard.Rumors.Any(x => x.Kind == "event" && x.Place == "tiel_empire") &&
    heard.Rumors.Count(x => x.Kind != "event") is > 0 and <= 3 && heard.Rumors.Where(x => x.Kind != "event").All(x => Math.Abs(x.Deviation) > 0.3),
    "The inn must tell the famine and up to 3 prices more than 30% off, for the drink fee");
// All rumours listed here (not just the top 3) so the glut is not crowded out by bigger shortages.
var glutSim = new Simulation(live with { PriceModel = live.PriceModel with { Noise = null }, Rumors = live.Rumors with { MaxPriceRumors = 99 } }, "kornfeld", 6);
glutSim.Market.AddStock("salzbrueck", "grain", 200_000);
var glut = glutSim.HearRumors();
Require(glut.Rumors.Any(x => x.Kind == "glut" && x.Place == "salzbrueck" && x.Subject == "grain"), "A crashed price must be told as a glut");
var quiet = new Simulation(rules, "kornfeld").HearRumors();
Require(quiet.Failure == RumorFailure.None && quiet.Rumors.Count == 0, "Nothing unusual: no rumours");
var walker = new Simulation(rules, "kornfeld"); walker.BeginTravel("tiel");
Require(walker.HearRumors().Failure == RumorFailure.InTransit, "No inn on the road");
// Save and reload keep noise, active events and the market's random state.
var liveSim = new Simulation(live, "kornfeld", 99);
liveSim.Market.StartEvent("tiel_empire", "harvest_failure", 30);
liveSim.AdvanceTime(5);
var liveJson = liveSim.Save();
var liveLoaded = Simulation.Load(live, liveJson);
Require(liveLoaded.Save() == liveJson && Math.Abs(liveLoaded.Market.BuyPrice("kornfeld", "grain") - liveSim.Market.BuyPrice("kornfeld", "grain")) < 1e-12,
    "Save must keep price noise and national events");
liveSim.AdvanceTime(10); liveLoaded.AdvanceTime(10);
Require(liveLoaded.Save() == liveSim.Save(), "Loaded market must continue on the same random path");
Console.WriteLine($"PASS 16 Prices: start cash 500, Tiel grain {calmTiel.BuyPrice("tiel", "grain"):F1}, 10 years of noise keep Kornfeld grain {kornLo:F1}–{kornHi:F1} (band 5–15) and Eisenburg {eisenLo:F1}–{eisenHi:F1} (band 5–20), noise sd {noiseSd:P0} max {noiseMax:P0}, harvest failure lifts the whole empire (Kornfeld {before16.k:F1}→{famineKorn:F1}, Eisenburg {before16.e:F1}→{famineEisen:F1}) but not Tamast, {starts} famines in 100 years × 2 countries (expected ~{famineExpected:F0}), at war every year {warStarts} vs peace {peaceStarts}, inn rumours for {live.Rumors.Fee:F0} (famine + {heard.Rumors.Count(x => x.Kind != "event")} prices, glut, none when calm, none on the road), save keeps noise and events.");

return 0;

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
