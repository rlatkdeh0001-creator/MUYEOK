using System.Globalization;
using System.Text.RegularExpressions;
using Muyeok.Core;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: Economy.Tests <repository root>");
    return 2;
}

var root = args[0];
// 01–44 keep their original 12-city world (e8cf5d9). Run tools/exp2/checks for the live map.
var configured = Balance.Load(Path.Combine(root, "game", "tests", "fixtures", "exp1-12.json"));
var live = configured with { Schedule = new(), CargoMerge = new() }; // 01–38 always use the original daily rules
// Tests 01–15 check the supply model against the hand-calculated reference, so daily price noise and national
// events are switched off there. Test 16 checks noise and events with the live data.
// Tests 01–18 also run without rival companies (test 19) and city growth (test 18) so their numbers stay exact.
var rules = live with { PriceModel = live.PriceModel with { Noise = null, Events = null },
    Population = live.Population with { Growth = null }, Rivals = Array.Empty<RivalRules>() };
var market = new Market(rules);
var benchmark = File.ReadAllText(Path.Combine(root, "artifacts", "exp1-cities-20261211", "checker.log"));
var section = benchmark[benchmark.IndexOf("[2]", StringComparison.Ordinal)..benchmark.IndexOf("[3]", StringComparison.Ordinal)];
var expected = Regex.Matches(section, @"(?m)^\s{2}(?<city>\S+)\s+(?<good>.+?)\s+가격\s+(?<price>[\d.]+)");

// Listing count follows the data: goods the city produces + goods of the need groups it asks for (P1d).
HashSet<string> Listed(City c) => c.Prod.Where(p => p.Value > 0).Select(p => p.Key)
    .Union(rules.Population.Needs(c).Keys.SelectMany(n => rules.Population.NeedGroups[n].Goods))
    .Union(c.Prod.Keys.Where(rules.Processing.ContainsKey).Select(g => rules.Processing[g].Input)).ToHashSet();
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
// Tiel's dear grain is the loss-making lot here. Since 2026-12-04 grain bought in the capital may be sold at a loss,
// so this mechanics check treats Tiel as an ordinary city (the capital exception is checked in test 17).
var food = new Simulation(oneHorse with { Cities = new(oneHorse.Cities) { ["tiel"] = oneHorse.Cities["tiel"] with { Capital = false } } }, "tiel");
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
// Lamarche requests grain but does not grow it, so it never sells grain: the inn charges 3× (user decision 2026-12-04).
var border = new Simulation(calm with { Supply = rules.Supply with { PerPersonMonth = 30, PerHorseMonth = 0 } }, "lamarche");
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
Require(wagon.BeginTravel("lamarche") && wagon.TravelDaysLeft == 10, $"Wagon on the 6-day mountain road must take 10 days (×0.9×0.7), got {wagon.TravelDaysLeft}");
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
flow.SetRoadState("tiel", "holzhafen", "blocked");
var tielRoads = rules.Routes.Count(r => r.A == "tiel" || r.B == "tiel");
var cutFlow = rules.PriceModel.BackgroundTradeRate * (tielRoads - 4) / tielRoads;
var frontFlow = cutFlow * rules.BackgroundTrade.WarFactor["war_front"];
Require(Math.Abs(flow.FlowRate("tiel") - cutFlow) < 1e-12, "Flow follows the fraction of unblocked roads");
flow.SetWarState("tiel", "war_front");
Require(Math.Abs(flow.FlowRate("tiel") - frontFlow) < 1e-12, "War front multiplies the flow by 0.3");
Console.WriteLine($"PASS 12 Market depth & flow: 20 hides in Tiel −{drop:P1} (reference −{refDrop:P0}); Tiel flow 0.08 → {cutFlow:F4} with 4/{tielRoads} roads blocked → {frontFlow:F4} at war front.");
// ── 13 P1b: manual travel, encounters, desert, foreign trade, offline ──────────────────
// Manual driving doubles the distance per world day.
var manual = new Simulation(routeRules, "kornfeld");
manual.BeginTravel("tiel");
Require(manual.SetManual(true) && manual.TravelDaysLeft == 2, "Manual driving must halve the 4-day road");
manual.AdvanceTime(2);
Require(manual.CityId == "tiel" && manual.Destination is null && manual.Day == 2 && !manual.Manual,
    "Manual trip Kornfeld → Tiel must arrive on day 2 and switch manual off");
Require(!manual.SetManual(true), "Manual needs an active journey");

// Desert: camels speed up the Kornfeld–Tamast road by +1% each, capped at 50.
// The desert-cap check isolates the size penalty (checked separately below).
var noSize = routeRules with { Travel = routeRules.Travel with { SizePenalty = routeRules.Travel.SizePenalty with { PenaltyPerExtra = 0 } } };
var camelRules = noSize with { Player = noSize.Player with { StartParty = new StartParty(Enumerable.Repeat("camel", 60).ToArray(), 0) } };
var caravan = new Simulation(camelRules, "kornfeld");
Require(Math.Abs(caravan.DesertBonus - 0.5) < 1e-12, "60 camels must cap the desert bonus at +50%");
caravan.BeginTravel("tamast");
Require(caravan.TravelDaysLeft == 3 && Math.Abs(caravan.TravelRate - 1.5) < 1e-12, "4-day desert road at ×1.5 takes 3 displayed days");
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
saver.BeginTravel("lamarche");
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
Console.WriteLine($"PASS 13 P1b: manual ×2 (4→2 days), desert +50% cap (4→3 displayed days), customs, encounters wait/avoid/fight ({rate:P0} of {fights} small fights won, formula 64%), save round-trip, offline month: idle 300-cash company bankrupt={report.Bankrupt} (cash {report.CashBefore:F0} → {report.CashAfter:F0}); solvent company 21,600 days in {perf.Elapsed.TotalSeconds:F2}s.");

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
exporter.BeginTravel("tamast"); exporter.AdvanceTime(4);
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
Require(Math.Abs(popMarket.DailyNeed("lamarche", "식료품") - 100) < 1e-9 && Math.Abs(popMarket.DailyNeed("kornfeld", "식료품") - 200) < 1e-9 &&
    Math.Abs(popMarket.DailyNeed("kornfeld", "주류") - 100) < 1e-9 &&
    Math.Abs(rules.Population.GroupNeed(10_000, 100) - 300) < 1e-9 && Math.Abs(rules.Population.GroupNeed(10_000, 1_000) - 200) < 1e-9 &&
    Math.Abs(rules.Population.GroupNeed(10_000, 10_000) - 100) < 1e-9 &&
    rules.Population.GroupNeed(3_000, 100) > 200 && rules.Population.GroupNeed(3_000, 100) < 300,
    "Tab need: 100 when the category opens, +100 per tenfold population (10,000 city: 300 / 200 / 100), smooth in between");
Require(Math.Abs(popMarket.DailyProduction("kornfeld", "grain") - 1_100) < 1e-9, "Kornfeld (1,000) grain 1,100/day");
// Categories add up by population: 100 → category 1, 1,000 → 2, 10,000 → 3, 100,000 → 4 (luxury), 500,000 → nothing new.
string[] ClassesOf(params int[] cats) => rules.Goods.Values.Where(g => cats.Contains(g.Category)).Select(g => g.Class).Distinct().OrderBy(x => x).ToArray();
Require(popMarket.Needs("lamarche").OrderBy(x => x).SequenceEqual(ClassesOf(1)) &&
    popMarket.Needs("kornfeld").OrderBy(x => x).SequenceEqual(ClassesOf(1, 2)) &&
    popMarket.Needs("tiel").OrderBy(x => x).SequenceEqual(ClassesOf(1, 2, 3, 4)), "Need groups must follow GOODS categories by population");
var capital = new Market(rules with { Cities = new(rules.Cities) { ["tiel"] = rules.Cities["tiel"] with { Pop = 500_000 } } });
Require(capital.Needs("tiel").Count() == ClassesOf(1, 2, 3, 4).Length, "500,000 adds no new need group");
Require(rules.Population.GroupOf("cloth") == "직물" && rules.Goods["cloth"].Category == 2 && rules.Goods["monster"].Category == 2 && rules.Goods["wool"].Category == 2 &&
    popMarket.Needs("kornfeld").Contains("직물") && popMarket.Needs("kornfeld").Contains("섬유"), "섬유 and 직물 are category 2: needed from 1,000 people");
// Any good of a class fills the need: grain and sausage both feed Lamarche; they share one price pool.
var subst = new Market(rules);
var sausage0 = subst.SellPrice("lamarche", "sausage");
subst.AddStock("lamarche", "grain", 1_000);
Require(subst.SellPrice("lamarche", "sausage") < sausage0 * 0.9, "Selling grain must also lower what Lamarche pays for sausage (same 식료품 need)");
Require(popMarket.NeedFulfillment("kornfeld", "식료품") >= 0.999, "Kornfeld feeds itself");
foreach (var city in rules.Cities.Keys)
{
    var f = popMarket.Fulfillment(city);
    Require(f >= rules.Population.ShrinkBelow && f <= 1.0, $"NPC trade alone must keep {city} at or above 40% (got {f:P0})");
}
var pureConsumer = popMarket.Fulfillment("lamarche");
var feed = new Market(rules);
for (var day = 0; day < 60; day++)
{
    foreach (var need in feed.Needs("lamarche").ToList())
        feed.AddStock("lamarche", rules.Population.NeedGroups[need].Goods[0], (int)Math.Ceiling(feed.DailyNeed("lamarche", need)));
    feed.AdvanceDay();
}
Require(feed.Fulfillment("lamarche") > rules.Population.GrowAt, $"Supplying all of Lamarche's needs for 60 days must lift fulfillment above 70% (got {feed.Fulfillment("lamarche"):P0})");
Require(popMarket.CanBuy("tiel", "grain") && popMarket.BuyPrice("tiel", "grain") > popMarket.BuyPrice("kornfeld", "grain"), "Tiel sells grain at a higher price than Kornfeld");
Console.WriteLine($"PASS 15 Population: tab need 100 when opened +100 per tenfold (10,000 city 300/200/100), 섬유·직물 from 1,000, needs = GOODS tabs by category (100 → 1, 1,000 → 2, 10,000 → 3, 100,000 → 4), grain and sausage share 식료품, Kornfeld feeds itself, every city ≥ 40% on NPC trade (Lamarche {pureConsumer:P0}), all needs supplied 60 days → {feed.Fulfillment("lamarche"):P0}, Tiel grain {popMarket.BuyPrice("tiel", "grain"):F2} > Kornfeld {popMarket.BuyPrice("kornfeld", "grain"):F2}.");
// ── 16 Price bands and daily noise (user decisions 2026-12-04) ────────────────────────
Require(live.Player.StartingCash == 500m, "Starting cash is 500");
var calmTiel = new Market(rules);
Require(Math.Abs(calmTiel.BuyPrice("tiel", "grain") - 20) < 0.5, $"The capital sells grain at about 20 (got {calmTiel.BuyPrice("tiel", "grain"):F2})");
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
var noiseOnly = new Market(live with { PriceModel = live.PriceModel with { Events = null } }, 4242);
var devs = new List<double>();
for (var day = 0; day < 3_600; day++)
{
    noiseOnly.AdvanceDay();
    foreach (var c in new[] { "kornfeld", "tiel", "eisenburg" }) devs.Add(Math.Log(noiseOnly.Deviation(c, "grain")));
}
var noiseSd = Math.Sqrt(devs.Average(x => x * x));
var noiseMax = devs.Max(x => Math.Abs(Math.Exp(x) - 1));
Require(noiseSd > 0.07 && noiseSd < 0.13 && noiseMax <= 0.4 + 1e-9, $"Noise must be about ±10% and at most ±40% (sd {noiseSd:P1}, max {noiseMax:P1})");
Console.WriteLine($"PASS 16 Prices: start cash 500, Tiel grain {calmTiel.BuyPrice("tiel", "grain"):F1}, 10 years with noise and events keep Kornfeld grain {kornLo:F1}–{kornHi:F1} (band 5–15) and Eisenburg {eisenLo:F1}–{eisenHi:F1} (band 5–20); noise alone sd {noiseSd:P0}, max {noiseMax:P0}.");

// ── 17 National events act on stocks (user decisions 2026-12-04) ───────────────────────
var evRules = rules with { PriceModel = rules.PriceModel with { Events = live.PriceModel.Events } };
var evData = live.PriceModel.Events!;
var calm17 = new Market(rules);
// Mechanics checks use only the event under test, so a random plague or migration cannot slow the stock pull.
Balance Only(params string[] ids) => rules with { PriceModel = rules.PriceModel with { Events = evData with {
    Events = evData.Events.Where(e => ids.Contains(e.Key)).ToDictionary(e => e.Key, e => e.Value) } } };
var famineOnly = Only("harvest_failure");
var famine = new Market(famineOnly, 1);
famine.StartEvent("tiel_empire", "harvest_failure", 90);
Require(Math.Abs(famine.BuyPrice("kornfeld", "grain") - calm17.BuyPrice("kornfeld", "grain")) < 0.05, "An event does not jump the price on day one");
var rise = new List<double>();
for (var day = 0; day < 40; day++) { famine.AdvanceDay(); rise.Add(famine.BuyPrice("kornfeld", "grain")); }
var day15 = rise[14] / calm17.BuyPrice("kornfeld", "grain"); var day40 = rise[39] / calm17.BuyPrice("kornfeld", "grain");
Require(day15 > 1.25 && day40 > 1.4 && rise[39] <= 15 + 1e-9, $"Famine prices climb over about 15 days toward ×1.5 (day 15 ×{day15:F2}, day 40 ×{day40:F2})");
var eisenFamine = famine.SellPrice("eisenburg", "grain") / calm17.SellPrice("eisenburg", "grain");
Require(eisenFamine > 1.5 && Math.Abs(famine.SellPrice("tamast", "grain") - calm17.SellPrice("tamast", "grain")) < 1e-6 &&
    Math.Abs(famine.BuyPrice("eisenburg", "iron") - calm17.BuyPrice("eisenburg", "iron")) < 1e-6,
    "Famine raises food across the empire only (not Tamast, not iron)");
// The player pours 30 days of Eisenburg's food need in: back to a normal price.
var poured = new Market(famineOnly, 1);
poured.StartEvent("tiel_empire", "harvest_failure", 90);
for (var day = 0; day < 40; day++) poured.AdvanceDay();
poured.AddStock("eisenburg", "grain", (int)(30 * poured.DailyNeed("eisenburg", "식료품")));
var afterPour = poured.SellPrice("eisenburg", "grain") / calm17.SellPrice("eisenburg", "grain");
Require(afterPour < 1.1, $"30 days of food must bring the famine price back to normal (×{afterPour:F2})");
// After the famine: back to normal in 15 days to 2 months, depending on a random recovery speed.
var recoveries = new List<int>();
for (ulong seed = 1; seed <= 12; seed++)
{
    var m = new Market(famineOnly, seed);
    m.StartEvent("tiel_empire", "harvest_failure", 60);
    for (var day = 0; day < 60; day++) m.AdvanceDay();
    var usual = calm17.SellPrice("eisenburg", "grain");
    var days = 0;
    while (m.SellPrice("eisenburg", "grain") > usual * 1.05 && days < 170) { m.AdvanceDay(); days++; }   // before the next harvest (day 240)
    recoveries.Add(days);
}
Require(recoveries.Min() >= 12 && recoveries.Max() <= 90 && recoveries.Average() is > 25 and < 60,
    $"Recovery within 5% must take about 15 days to 2 months (got {string.Join(",", recoveries)})");
// Annual harvest: famine 10% / bumper 10%; after a famine bumper 50% and no famine.
var century = new Market(evRules, 2024);
var harvests = new List<(string Realm, string Outcome)>();
for (var day = 0; day < 360 * 300; day++)
{
    century.AdvanceDay();
    if (century.DayOfYear == evData.Harvest.DayOfYear) foreach (var realm in century.RealmIds) harvests.Add((realm, century.LastHarvest(realm)));
}
var byRealm = harvests.GroupBy(h => h.Realm).ToDictionary(g => g.Key, g => g.Select(x => x.Outcome).ToList());
int famines = 0, bumpers = 0, afterFamine = 0, bumperAfterFamine = 0, famineAfterFamine = 0;
foreach (var seq in byRealm.Values)
    for (var i = 0; i < seq.Count; i++)
    {
        if (seq[i] == "harvest_failure") famines++;
        if (seq[i] == "bumper_harvest") bumpers++;
        if (i > 0 && seq[i - 1] == "harvest_failure") { afterFamine++; if (seq[i] == "bumper_harvest") bumperAfterFamine++; if (seq[i] == "harvest_failure") famineAfterFamine++; }
    }
var years17 = harvests.Count;
Require(famines > years17 * 0.06 && famines < years17 * 0.14 && bumpers > years17 * 0.08 && bumpers < years17 * 0.2 &&
    famineAfterFamine == 0 && bumperAfterFamine > afterFamine * 0.3 && bumperAfterFamine < afterFamine * 0.7,
    $"Harvests over {years17} country-years: famine {famines}, bumper {bumpers}, after famine {bumperAfterFamine}/{afterFamine} bumper");
var allEvents = century.History.Select(h => h.Event).Distinct().ToHashSet();
foreach (var id in evData.Events.Keys.Where(k => evData.Events[k].Roll is not ("war" or "postwar")))
    Require(allEvents.Contains(id), $"Event {id} must happen within 300 years");
Require(century.History.Where(h => h.Event == "harsh_winter").All(h => h.Day % 360 == 330 && h.Realm != "morkia") &&
    century.History.Where(h => h.Event == "heat_wave").All(h => h.Day % 360 == 150),
    "Cold winters start at winter only and never in the desert; heat waves in summer");
// War: no dice; the year after a war famine 50%; when it ends rebuilding, bandits likely.
var warM = new Market(evRules, 7);
warM.SetWarState("eisenburg", "war_front");
warM.AdvanceDay();
Require(warM.ActiveEvents.ContainsKey(("tiel_empire", "war")), "A war front means war in the whole country");
var warFamine = 0; var warYearsN = 0;
for (var day = 0; day < 360 * 100; day++)
{
    warM.AdvanceDay();
    if (warM.DayOfYear == evData.Harvest.DayOfYear) { warYearsN++; if (warM.LastHarvest("tiel_empire") == "harvest_failure") warFamine++; }
}
Require(warFamine > warYearsN * 0.35 && warFamine < warYearsN * 0.65, $"The year after a war: famine about 50% ({warFamine}/{warYearsN})");
warM.SetWarState("eisenburg", "peace");
warM.AdvanceDay();
Require(!warM.ActiveEvents.ContainsKey(("tiel_empire", "war")) && warM.ActiveEvents.ContainsKey(("tiel_empire", "postwar")), "Peace brings postwar rebuilding");
// Other systems: encounters, speed, customs.
var sys = new Market(evRules, 8);
sys.StartEvent("tiel_empire", "monster_migration", 40);
sys.StartEvent("tiel_empire", "harsh_winter", 40);
sys.StartEvent("morkia", "trade_dispute", 90);
Require(Math.Abs(sys.EncounterMult("kornfeld", "tiel") - 2.5) < 1e-9 && Math.Abs(sys.SpeedMult("kornfeld", "tiel") - 0.7) < 1e-9 &&
    Math.Abs(sys.TariffMult("morkia") - 2) < 1e-9 && sys.TariffMult("tiel_empire") == 1, "Events reach encounters, speed and customs");
var traveller = new Simulation(evRules, "kornfeld");
traveller.Market.StartEvent("tiel_empire", "harsh_winter", 40);
traveller.BeginTravel("tiel");
Require(Math.Abs(traveller.TravelRate - 0.7) < 1e-9, "A cold winter slows the road to 70%");
var disputed = new Simulation(evRules, "tamast");
var tariffNormal = disputed.Quote("spice", true, 1).Total;
disputed.Market.StartEvent("morkia", "trade_dispute", 90);
Require(disputed.Quote("spice", true, 1).Total > tariffNormal * 1.2m, "A trade dispute doubles customs");
// Food loss: blocked only in ordinary times; allowed when bought in the capital or around any event (user decision 2026-12-04).
// The party does not eat here, so the lots stay whole (this checks the loss rule, not supply).
var noEating = famineOnly with { Supply = famineOnly.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 } };
var capitalGrain = new Simulation(noEating, "tiel");
var capitalBuy = capitalGrain.Trade("grain", true, 5);
capitalGrain.BeginTravel("kornfeld"); capitalGrain.AdvanceTime(4);
var capitalSale = capitalGrain.Trade("grain", false, 5);
Require(capitalGrain.CityId == "kornfeld" && capitalSale.Units == 5 && capitalSale.Average < capitalBuy.Average,
    "Grain bought in the capital may be sold at a loss");
var famineGrain = new Simulation(noEating, "kornfeld");
famineGrain.Market.StartEvent("tiel_empire", "harvest_failure", 60);
famineGrain.AdvanceTime(30);
var famineBuy = famineGrain.Trade("grain", true, 20);
famineGrain.Market.EndEvent("tiel_empire", "harvest_failure");
famineGrain.BeginTravel("salzbrueck"); famineGrain.AdvanceTime(5);
for (var day = 0; day < 80; day++) famineGrain.AdvanceDay();
var famineSale = famineGrain.Trade("grain", false, 20);
Require(famineSale.Units == 20 && famineSale.Average < famineBuy.Average, "Grain bought during a famine may be sold at a loss after it");
// Bought in ordinary times, then a bumper harvest: while it lasts the grain may be sold at a loss too.
var bumperRules = Only("bumper_harvest") with { Supply = famineOnly.Supply with { PerPersonMonth = 0, PerHorseMonth = 0 } };
var bumperGrain = new Simulation(bumperRules, "kornfeld");
for (var day = 0; day < 10; day++) bumperGrain.AdvanceDay();
var bumperBuy = bumperGrain.Trade("grain", true, 20);
bumperGrain.Market.StartEvent("tiel_empire", "bumper_harvest", 90);
bumperGrain.BeginTravel("salzbrueck"); bumperGrain.AdvanceTime(5);
for (var day = 0; day < 40; day++) bumperGrain.AdvanceDay();
bumperGrain.Market.AddStock("salzbrueck", "grain", 50_000);   // the same glut as the ordinary case below
var bumperSale = bumperGrain.Quote("grain", false, 20);
Require(bumperSale.Allowed && bumperSale.Average < bumperBuy.Average, $"During a bumper harvest food may be sold at a loss ({bumperBuy.Average:F2} → {bumperSale.Average:F2})");
var ordinary = new Simulation(Only("bumper_harvest") with { Supply = bumperRules.Supply }, "kornfeld");
ordinary.Trade("grain", true, 20);
ordinary.BeginTravel("salzbrueck"); ordinary.AdvanceTime(5);
ordinary.Market.AddStock("salzbrueck", "grain", 50_000);   // a glut, but no event: ordinary times
Require(ordinary.Quote("grain", false, 20).Failure == TradeFailure.Loss, "In ordinary times food is still never sold at a loss");
// Inn: one drink, one rumour; prices one road away by class; events of this country only (border17 and capital exceptions).
var inn17 = new Simulation(evRules with { Rumors = live.Rumors }, "salzbrueck", 5);
inn17.Market.StartEvent("tiel_empire", "harvest_failure", 90);
inn17.Market.StartEvent("morkia", "plague", 90);
for (var day = 0; day < 30; day++) inn17.AdvanceDay();
var pool17 = inn17.RumorPool();
var nearSalz = new HashSet<string> { "tiel", "kornfeld", "holzhafen", "sandburg" };
Require(pool17.Any(x => x.Kind == "event" && x.Place == "tiel_empire" && x.Stage == 1) && !pool17.Any(x => x.Place == "morkia"),
    "Salzbrueck hears its own country's famine (in full swing), not the desert's plague");
var priceRumors = pool17.Where(x => x.Kind is "shortage" or "glut").ToList();
Require(priceRumors.Count > 0 && priceRumors.All(x => nearSalz.Contains(x.Place)) &&
    priceRumors.GroupBy(x => (x.Place, x.Subject)).All(g => g.Count() == 1) && priceRumors.All(x => Math.Abs(x.Deviation) > 0.3),
    "Price rumours: only cities one road away, never Salzbrueck itself, one line per class");
var cash17 = inn17.Cash;
var first = inn17.HearRumors(); var second = inn17.HearRumors();
Require(first.Rumors.Count == 1 && second.Rumors.Count == 1 && first.Rumors[0] != second.Rumors[0] && inn17.Cash == cash17 - 2 * live.Rumors.Fee,
    "Each drink tells one new rumour");
for (var i = 0; i < pool17.Count; i++) inn17.HearRumors();
Require(inn17.HearRumors().Rumors.Count == 0, "When everything is told, a drink tells nothing new");
var border17 = new Simulation(evRules, "kornfeld", 5);
border17.Market.StartEvent("morkia", "plague", 90);
Require(border17.RumorPool().Any(x => x.Place == "morkia"), "Kornfeld borders Morkia by road: it hears the desert's events");
var grenz = new Simulation(evRules, "lamarche", 5);
grenz.Market.StartEvent("morkia", "plague", 90);
Require(!grenz.RumorPool().Any(x => x.Place == "morkia"), "Lamarche does not hear the desert");
var fest = new Market(evRules, 99);
var announced = false;
for (var day = 0; day < 360 * 40 && !announced; day++) { fest.AdvanceDay(); announced = fest.PendingEvents.Keys.Any(k => k.Event == "festival"); }
Require(announced, "Festivals are announced before they start");
// Save keeps events, announcements and recovery.
var save17 = new Simulation(evRules, "kornfeld", 99);
save17.Market.StartEvent("tiel_empire", "harvest_failure", 30);
save17.AdvanceTime(35);
var json17 = save17.Save();
var load17 = Simulation.Load(evRules, json17);
Require(load17.Save() == json17, "Save keeps events and recovery");
save17.AdvanceTime(20); load17.AdvanceTime(20);
Require(load17.Save() == save17.Save(), "Loaded events continue the same way");
Console.WriteLine($"PASS 17 Events: famine climbs over ~15 days (×{day15:F2} on day 15, ×{day40:F2} on day 40, Eisenburg ×{eisenFamine:F2}), 30 days of food → ×{afterPour:F2}, recovery {recoveries.Min()}–{recoveries.Max()} days (avg {recoveries.Average():F0}), {years17} harvest years: famine {famines}, bumper {bumpers}, after famine bumper {bumperAfterFamine}/{afterFamine}, after war famine {warFamine}/{warYearsN}, all {evData.Events.Count} events seen, migration/winter/dispute reach encounters/speed/customs, food sells at a loss only around events or from the capital (famine, bumper) and never in ordinary times, inn one rumour per drink within one road and own country (border and capital exceptions), save round-trip.");

// ── 18 City growth (P2; user decisions 2026-12-04 + drafts) ─────────────────────────────
var growRules = rules with { Population = rules.Population with { Growth = live.Population.Growth } };
var g18 = live.Population.Growth!;
// Nobody brings anything: NPC trade alone keeps cities between 40% and 70%, so nobody grows or shrinks.
var idle18 = new Market(growRules, 3);
var pops0 = growRules.Cities.Keys.ToDictionary(c => c, idle18.Population);
for (var day = 0; day < 720; day++) idle18.AdvanceDay();
var idleChanged = growRules.Cities.Keys.Where(c => idle18.Population(c) != pops0[c]).ToList();
// Feeding Lamarche everything it asks for: it grows, but stops below 1,000 until merchants brought 30 days of food.
var fed = new Market(growRules, 3);
for (var day = 0; day < 360 * 40; day++)
{
    foreach (var need in fed.Needs("lamarche").ToList())
        fed.AddStock("lamarche", growRules.Population.NeedGroups[need].Goods[0], (int)Math.Ceiling(fed.DailyNeed("lamarche", need)));
    fed.AdvanceDay();
}
var capped = fed.Population("lamarche");
Require(capped == 999, $"Without the food gauge Lamarche must stop at 999 (got {capped})");
fed.DeliverFood("lamarche", (int)Math.Ceiling(fed.FoodGaugeGoal("lamarche")));
for (var day = 0; day < 60; day++)
{
    foreach (var need in fed.Needs("lamarche").ToList())
        fed.AddStock("lamarche", growRules.Population.NeedGroups[need].Goods[0], (int)Math.Ceiling(fed.DailyNeed("lamarche", need)));
    fed.AdvanceDay();
}
Require(fed.Population("lamarche") >= 1_000 && fed.Needs("lamarche").Count() > 4 && fed.FoodGauge("lamarche") < 1,
    $"With the food gauge full it crosses 1,000, opens category 2 and spends the gauge (pop {fed.Population("lamarche")})");
var firstMonths = fed.GrowthLog.Where(x => x.City == "lamarche").Take(3).Select(x => (double)x.To / x.From - 1).ToList();
Require(firstMonths.All(x => x is > 0.004 and < 0.021), $"Growth must be +0.5%~+2% a month (got {string.Join(", ", firstMonths.Select(x => x.ToString("P1")))})");
// Starved: block every road of Salzbrueck and dump nothing → fulfillment falls under 40% → it shrinks, never below 100.
var starve = new Market(growRules, 3);
foreach (var route in growRules.Routes.Where(x => x.A == "lamarche" || x.B == "lamarche")) starve.SetRoadState(route.A, route.B, "blocked");
for (var day = 0; day < 360 * 3; day++) starve.AdvanceDay();
Require(starve.Fulfillment("lamarche") < growRules.Population.ShrinkBelow && starve.Population("lamarche") == g18.MinPop,
    $"A cut-off town shrinks to the floor (fulfillment {starve.Fulfillment("lamarche"):P0}, pop {starve.Population("lamarche")})");
// A city that grows keeps its prices continuous and its market keeps working; the player's food sales fill the gauge.
var gaugeSim = new Simulation(routeRules with { Population = growRules.Population }, "kornfeld");   // no encounters, no eating
gaugeSim.Trade("grain", true, 20);
gaugeSim.BeginTravel("lamarche"); gaugeSim.AdvanceTime(6);
gaugeSim.Trade("grain", false, 20);
Require(gaugeSim.Market.FoodGauge("lamarche") == 20, "Food a merchant brings fills the city's food gauge");
var saveGrow = new Simulation(growRules, "kornfeld", 4);
saveGrow.Market.SetPopulation("salzbrueck", 12_000);
saveGrow.Market.DeliverFood("salzbrueck", 77);
var growJson = saveGrow.Save();
var growLoaded = Simulation.Load(growRules, growJson);
Require(growLoaded.Market.Population("salzbrueck") == 12_000 && growLoaded.Market.FoodGauge("salzbrueck") == 77 && growLoaded.Save() == growJson,
    "Save keeps population and food gauges");
var idleText = string.Join(", ", growRules.Cities.Keys.Select(c => $"{c} {pops0[c]}→{idle18.Population(c)} ({idle18.Fulfillment(c):P0})"));
Console.WriteLine($"PASS 18 Growth: 2 years of NPC trade only: {idleText}; fully supplied Lamarche grows {string.Join("/", firstMonths.Select(x => x.ToString("P1")))} a month and stops at 999 until 30 days of food came in, then crosses 1,000 and opens category 2, a cut-off town shrinks to 100, merchants' food fills the gauge, save keeps it.");

// ── 19 Rival company (P2; RIVALS.md: same rules, same market) ────────────────────────────
// User decision 2026-12-10: the rival trades like a person by simulation (live prices only where it stands) and what it
// does leaves a record (its books). The player just waits in Kornfeld; enough cash that the player's own food bills
// never end the world. Set MUYEOK_BOOKS_DIR to also write the rivals' books as CSV files.
var booksDir = Environment.GetEnvironmentVariable("MUYEOK_BOOKS_DIR");
if (string.IsNullOrEmpty(booksDir)) booksDir = null;
var rivalRules = rules with { Rivals = live.Rivals, Player = rules.Player with { StartingCash = 1_000_000m } };
var world = new Simulation(rivalRules, "kornfeld", 2026);
Require(world.Rivals.Count == 1 && world.Rivals[0].Sim.Market == world.Market && world.Rivals[0].Sim.Stables == world.Stables &&
    world.Rivals[0].Sim.Cash == live.Player.StartingCash && world.Rivals[0].Sim.CityId == live.Rivals[0].StartCity &&
    world.Rivals[0].Sim.Animals == new Simulation(live, "kornfeld").Animals,
    "The rival shares the player's market and stables and starts like the player (cash and party) in its own city");
var rv19 = world.Rivals[0];
var worth0 = rv19.Worth;
var watch = System.Diagnostics.Stopwatch.StartNew();
var trips = 0; var lastCity = rv19.Sim.CityId; var visited = new HashSet<string> { lastCity };
for (var day = 0; day < 720; day++)
{
    world.AdvanceDay();
    if (rv19.Sim.CityId != lastCity) { trips++; lastCity = rv19.Sim.CityId; visited.Add(lastCity); }
}
var twoYears = watch.Elapsed.TotalSeconds;
var worth2y = rv19.Worth; var animals2y = rv19.Sim.Animals; var cash2y = rv19.Sim.Cash; var wagons2y = rv19.Sim.Wagons;
Require(!rv19.Bankrupt && trips >= 20 && visited.Count >= 3, $"The rival must trade around ({trips} arrivals, {visited.Count} cities)");
Require(rv19.Worth > worth0 * 3 && rv19.Sim.Animals > 5, $"Left alone for 2 years the rival must grow (worth {worth0:F0} → {rv19.Worth:F0}, animals {rv19.Sim.Animals})");
// Its books hold every coin (opening cash + every booked line = cash now) and keep each year's summary.
var books19 = rv19.Books;
Require(Math.Abs(books19.Opening + books19.Booked - rv19.Sim.Cash) < 0.01m,
    $"The rival's books must balance ({books19.Opening:F2} + {books19.Booked:F2} vs cash {rv19.Sim.Cash:F2})");
Require(books19.Years.Count == 2 && books19.Years.All(y => y.Trips > 0 && y.Sales > 0 &&
        Math.Abs(y.Sales - y.Purchases - y.Caravan - y.Costs - y.Net) < 0.01m),
    $"The books keep a summary of each year that adds up ({books19.Years.Count} years)");
var bookTrips19 = books19.Years.Sum(y => y.Trips) + books19.Current.Trips;
Require(new[] { "buy", "sell", "depart", "trip", "horse" }.All(k => books19.Entries.Any(e => e.Kind == k)) && bookTrips19 >= 20,
    $"The books record buying, selling, departures, trips and new horses ({bookTrips19} trips)");
if (booksDir is not null) WriteBooks(Path.Combine(booksDir, "rival_normal_2y_world.csv"), rv19, rivalRules);
// It trades like a person: two worlds that differ only in markets far from the rival (every far need emptied, so
// prices there jump) make the same first move — it only knows far cities by what it saw there or their usual prices.
var peekA = new Simulation(rivalRules, "kornfeld", 99);
var peekB = new Simulation(rivalRules, "kornfeld", 99);
var rivalHome = live.Rivals[0].StartCity;
var stockA = peekA.Market.ExportStock();
var stockB = new Dictionary<string, double>(stockA);
foreach (var key in stockA.Keys.Where(k => k.StartsWith("N|", StringComparison.Ordinal) && !k.StartsWith($"N|{rivalHome}|", StringComparison.Ordinal)))
    stockB[key] = 1;
peekA.Market.ImportStock(stockA);
peekB.Market.ImportStock(stockB);
var jumps = rivalRules.Cities.Keys.Where(c => c != rivalHome).SelectMany(c => rivalRules.Goods.Keys
    .Where(gd => peekB.Market.Accepts(c, gd) && !peekB.Market.CanBuy(c, gd))
    .Select(gd => peekB.Market.SellPrice(c, gd) / peekA.Market.SellPrice(c, gd))).ToList();
Require(jumps.Count > 0 && jumps.Average() > 1.3, $"Emptied far markets must pay more (×{jumps.DefaultIfEmpty(1).Average():F2})");
var peekRa = peekA.Rivals[0]; var peekRb = peekB.Rivals[0];
peekRa.Act(); peekRb.Act();
Require(peekRa.Sim.Destination is not null && peekRa.Sim.Destination == peekRb.Sim.Destination &&
    peekRa.Sim.CargoCount == peekRb.Sim.CargoCount && peekRa.Sim.Cash == peekRb.Sim.Cash,
    $"The rival must not see live prices where it is not (first move {peekRa.Sim.Destination} with {peekRa.Sim.CargoCount} goods vs {peekRb.Sim.Destination} with {peekRb.Sim.CargoCount})");
// Save and reload keep the rival, its mind and its books, and continue the same way.
var worldJson = world.Save();
var worldLoaded = Simulation.Load(rivalRules, worldJson);
Require(worldLoaded.Save() == worldJson, "Save keeps the rival and its books");
world.AdvanceTime(30); worldLoaded.AdvanceTime(30);
Require(worldLoaded.Save() == world.Save(), "A loaded rival continues the same way");
// Bankruptcy and victory: a rival 360 days in debt goes bankrupt; with every rival gone the player wins.
rv19.Sim.DebugSetCash(-1_000_000m);
for (var day = 0; day < 400 && !world.Victory; day++) world.AdvanceDay();
Require(rv19.Bankrupt && world.Victory && world.DrainEvents().Any(e => e.Kind == "victory"), "All rivals bankrupt → victory");
Require(rv19.Books.Entries.Any(e => e.Kind == "bankrupt") && rv19.Books.Entries.Any(e => e.Kind == "interest") &&
    Math.Abs(rv19.Books.Opening + rv19.Books.Booked - rv19.Sim.Cash) < 0.01m,
    "The books record the debt interest and the bankruptcy, and still balance");
// Offline: a real month (21,600 game days) with the rival still runs fast.
var offline = new Simulation(rivalRules, "kornfeld", 7);
watch.Restart();
offline.CatchUp(21_600);
var monthSeconds = watch.Elapsed.TotalSeconds;
Require(monthSeconds < 20, $"A real month offline with a rival must stay quick (took {monthSeconds:F1}s)");
Console.WriteLine($"PASS 19 Rival: {rv19.Name} shares the market and stables and starts like the player, 2 years alone → {trips} arrivals over {visited.Count} cities, {bookTrips19} trips in its books, worth {worth0:F0} → {worth2y:F0} (cash {cash2y:F0}, horses 5 → {animals2y}, wagons {wagons2y}); books balance, yearly summaries add up; no peeking at far live prices; save/load continues the same; 360 days in debt → bankrupt → victory; a real month offline with the rival {monthSeconds:F1}s (offline rival {offline.Rivals[0].Sim.Animals} horses; 2 years {twoYears:F1}s).");

// ── 20 Rival difficulty (user decision 2026-12-10) ──────────────────────────────────────
// Every level starts like the player and grows by the player's rules; the level only changes how well the rival judges
// (draft knobs: price reading error, roads it looks along, counting on its own lot moving prices, share of spare cash
// put into the caravan). Two idle years at each level: harder levels must end up richer.
var byLevel = new Dictionary<string, (decimal Worth, int Animals, int Trips, int MaxLegs, decimal Cash, string Pace)>();
foreach (var level in new[] { "easy", "normal", "hard", "master" })
{
    var lr = rules with { Rivals = live.WithRivalDifficulty(level).Rivals, Player = rules.Player with { StartingCash = 1_000_000m } };
    Require(lr.Rivals[0].StartingCash == live.Player.StartingCash, $"{level}: the rival starts with the player's cash");
    var w20 = new Simulation(lr, "kornfeld", 2026);
    var rv = w20.Rivals[0];
    var maxLegs = 0;
    var pace = new List<string>();
    for (var day = 0; day < 720; day++)
    {
        var wasStill = rv.Sim.Destination is null;
        w20.AdvanceDay();
        if (wasStill && rv.Sim.ActiveJourney is { } journey20) maxLegs = Math.Max(maxLegs, journey20.Legs.Count);
        if (w20.Day is 90 or 180 or 360 or 540) pace.Add($"{w20.Day}d {rv.Sim.Animals}");
    }
    Require(!rv.Bankrupt && Math.Abs(rv.Books.Opening + rv.Books.Booked - rv.Sim.Cash) < 0.01m,
        $"{level}: the rival survives 2 years and its books balance");
    byLevel[level] = (rv.Worth, rv.Sim.Animals, rv.Books.Years.Sum(y => y.Trips) + rv.Books.Current.Trips, maxLegs, rv.Sim.Cash,
        string.Join(" → ", pace));
    if (booksDir is not null) WriteBooks(Path.Combine(booksDir, $"rival_{level}_2y.csv"), rv, lr);
}
Require(byLevel["easy"].MaxLegs == 1, $"Easy looks only one road away (longest trip {byLevel["easy"].MaxLegs} roads)");
Require(byLevel["easy"].Worth < byLevel["normal"].Worth && byLevel["normal"].Worth < byLevel["hard"].Worth &&
    byLevel["hard"].Worth < byLevel["master"].Worth,
    "Harder rivals judge better and end up richer (" + string.Join(", ", byLevel.Select(x => $"{x.Key} {x.Value.Worth:F0}")) + ")");
Console.WriteLine("PASS 20 Rival difficulty: same start and growth rules, only judging differs; 2 idle years: " +
    string.Join(", ", byLevel.Select(x => $"{x.Key} worth {x.Value.Worth:F0} (cash {x.Value.Cash:F0}) / horses {x.Value.Pace} → 720d {x.Value.Animals} / trips {x.Value.Trips} / longest {x.Value.MaxLegs} roads")) + ".");


// ── 21 Rival caravans on the road and the 3D map (user decisions 2026-12-10) ─────────────────
// Rival caravans move on the player's clock, so the map shows where they really are. Within contact_km on one road the
// caravans meet: the rival judges at once (rob / take the player's price news / let pass); unless it robbed, the player
// picks rob, take its news or let it pass, and no choice until they are out of reach again lets it pass. Robbing is a
// fight by power as against monsters: the winner takes the loser's dearest goods (as many as fit), the loser loses a day.
var meetRules21 = rules with { Rivals = live.Rivals, Encounters = calm.Encounters, Player = rules.Player with { StartingCash = 100_000m } };
var contact21 = meetRules21.RivalMeet!.ContactKm;
var share21 = meetRules21.RivalMeet.RobShare;
Require(meetRules21.Map is { } map21 && meetRules21.Cities.Keys.All(c => map21.Cities.ContainsKey(c)) &&
    meetRules21.Routes.All(r => map21.Roads.ContainsKey($"{r.A}|{r.B}")),
    "The 3D map places every city and every road of routes_km");
double Gap21(Simulation w) => w.Spot!.Value.Along - w.Rivals[0].Sim.Spot!.Value.Along;
List<SimEvent> Step21(Simulation w, Func<Simulation, List<SimEvent>, bool> done, double step = 0.01, int max = 3000)
{
    var all = new List<SimEvent>();
    for (var n = 0; n < max; n++)
    {
        w.AdvanceTime(step);
        var ev = w.DrainEvents().ToList();
        all.AddRange(ev);
        if (done(w, ev)) break;
    }
    return all;
}
Simulation Road21(ulong seed, int grain = 0, int swords = 0, string level = "normal")
{
    var w = new Simulation(meetRules21 with { Rivals = live.WithRivalDifficulty(level).Rivals }, "kornfeld", seed);
    if (grain > 0) Require(w.Trade("grain", true, grain).Units == grain, $"Buy {grain} grain in Kornfeld");
    if (swords > 0) w.DebugCargo("sword", swords);
    Require(w.BeginTravel("tiel") && w.DebugRivalAhead(0, 30), "Set out for Tiel with the rival 30 km ahead, coming the other way");
    return w;
}
// (1) Same clock: a tenth of a day later a travelling rival is a tenth of a day further on (rate × 25 km/day).
var w21 = new Simulation(meetRules21, "kornfeld", 21);
for (var n = 0; n < 60 && w21.Rivals[0].Sim.Spot is null; n++) w21.AdvanceDay();
var clockChecked21 = false;
for (var n = 0; n < 200 && !clockChecked21; n++)
{
    var rv = w21.Rivals[0].Sim;
    var spot0 = rv.Spot; var rate0 = rv.TravelRate;
    w21.AdvanceTime(0.1);
    if (spot0 is { } b && rv.Spot is { } a && a.A == b.A && a.B == b.B && rate0 > 0 && rv.TravelRate == rate0 && w21.Day == rv.Day)
    {
        Require(Math.Abs(a.Km - b.Km - 0.1 * rate0 * meetRules21.Travel.BaseKmPerDay) < 1e-6,
            $"The rival moves with the player's clock ({b.Km:F3} → {a.Km:F3} km in 0.1 day at ×{rate0:F2})");
        clockChecked21 = true;
    }
}
Require(clockChecked21, "A travelling rival was found to check the clock");
// (2) Meeting: an empty-handed player is not worth robbing, so the rival offers to share news (it would learn
// Kornfeld and give Eisenburg: learns ≥ gives). Sharing copies every city the other saw more recently, with its day,
// both ways.
var a21 = Road21(2101);
var meetEvents21 = Step21(a21, (w, ev) => ev.Any(e => e.Kind == "meet"));
var gapAtMeet21 = Math.Abs(Gap21(a21));
Require(a21.PendingMeet is { RivalChoice: "share", Stage: "open" } && meetEvents21.Any(e => e.Kind == "meet_offer"),
    $"The rival offers the empty-handed player to share news ({a21.PendingMeet?.RivalChoice})");
Require(gapAtMeet21 <= contact21 && gapAtMeet21 > contact21 - 0.01 * 2 * meetRules21.Travel.BaseKmPerDay - 1e-9,
    $"They meet when {contact21} km apart on one road (gap {gapAtMeet21:F2} km)");
Require(Math.Abs(a21.PendingMeet!.WinChance - a21.Power / (a21.Power + a21.Rivals[0].Sim.Power)) < 1e-12,
    "Win chance = my power ÷ (my power + the rival's), as against monsters");
var rivalSeen21 = a21.Rivals[0].Sim.LastSeen.ToDictionary(x => x.Key, x => x.Value);
var mineBefore21 = a21.LastSeen.ToDictionary(x => x.Key, x => x.Value);
var newer21 = rivalSeen21.Count(x => !mineBefore21.TryGetValue(x.Key, out var m) || x.Value.Day > m.Day);
var theirNew21 = mineBefore21.Count(x => !rivalSeen21.TryGetValue(x.Key, out var m) || x.Value.Day > m.Day);
var cash21 = a21.Cash; var cargo21 = a21.CargoCount;
Require(a21.ResolveMeet("share") && a21.PendingMeet is null, "The player takes up the offer");
var shared21 = a21.DrainEvents().Single(e => e.Kind == "meet_shared");
Require(shared21.Units == newer21 && shared21.Amount == theirNew21 && newer21 >= 1 && theirNew21 >= 1 &&
    rivalSeen21.All(x => a21.LastSeen[x.Key].Day >= x.Value.Day) &&
    rivalSeen21.Where(x => !mineBefore21.ContainsKey(x.Key)).All(x => ReferenceEquals(a21.LastSeen[x.Key], x.Value)) &&
    mineBefore21.All(x => a21.Rivals[0].Sim.LastSeen[x.Key].Day >= x.Value.Day) && a21.Cash == cash21 && a21.CargoCount == cargo21,
    $"Sharing copies both ways the cities the other saw more recently, with their days ({newer21} in, {theirNew21} out), and costs nothing");
var notes21 = a21.Rivals[0].Books.Entries;
Require(notes21.Any(e => e.Kind == "meet" && e.Subject == "share") && notes21.Any(e => e.Kind == "shared"),
    "The rival's books record its offer and the sharing");
// Out of reach again. The rival then sees two more cities: next time it would give more than it learns, so it makes no
// offer and turns the player's offer down; the player may then fight for its news and goods.
Step21(a21, (w, ev) => w.Rivals[0].Sim.Spot is not { } s || Math.Abs(Gap21(w)) > contact21);
a21.Rivals[0].Sim.DebugRemember("tiel");
a21.Rivals[0].Sim.DebugRemember("salzbrueck");
Require(a21.DebugRivalAhead(0, 20), "Rival ahead again");
Step21(a21, (w, ev) => ev.Any(e => e.Kind == "meet"));
Require(a21.PendingMeet is { RivalChoice: "pass" }, $"With nothing to learn the rival makes no offer ({a21.PendingMeet?.RivalChoice})");
Require(a21.ResolveMeet("share") && a21.PendingMeet is { Stage: "refused" } && a21.DrainEvents().Any(e => e.Kind == "meet_refused") &&
    a21.Rivals[0].Books.Entries.Any(e => e.Kind == "refused"),
    "The rival turns down an offer that gives away more than it learns; the meeting stays open");
var refusedJson21 = a21.Save();
Require(Simulation.Load(meetRules21, refusedJson21).Save() == refusedJson21, "Save keeps a refused offer");
var myNewsBefore21 = a21.LastSeen.Count; var rivalCargoA21 = a21.Rivals[0].Sim.CargoCount; var myRoomA21 = a21.Capacity - a21.CargoCount;
Require(a21.ResolveMeet("fight") && a21.PendingMeet is null, "Fight for the refused news");
var fightEv21 = a21.DrainEvents();
var refusedFight21 = fightEv21.Single(e => e.Kind is "meet_won" or "meet_lost");
var newsEv21 = fightEv21.Single(e => e.Kind == "meet_news");
if (refusedFight21.Kind == "meet_won")
    Require(newsEv21.Units == 2 && a21.LastSeen.Count == myNewsBefore21 + 2 && refusedFight21.Units == Math.Min(myRoomA21, rivalCargoA21) &&
        a21.Rivals[0].Sim.StallDays == 1, $"Winning the fight takes the rival's 2 new cities and {refusedFight21.Units} goods");
else
    Require(newsEv21.Units == 0 && refusedFight21.Units == 0 && a21.StallDays == 1,
        "Losing the fight: the empty-handed player loses nothing but a day (the rival already knows everything it knows)");
// (3) No choice: once out of reach the rival has been let pass; nothing changed hands. A head-on pass lasts
// 2 × contact ÷ (25 + 25 km/day).
var b21 = Road21(2101);
Step21(b21, (w, ev) => ev.Any(e => e.Kind == "meet"));
var cashB21 = b21.Cash; var cargoB21 = b21.CargoCount; var rivalCargoB21 = b21.Rivals[0].Sim.CargoCount; var newsB21 = b21.LastSeen.Count;
var passSteps21 = 0;
var passEvents21 = Step21(b21, (w, ev) => { passSteps21++; return w.PendingMeet is null; });
var passDays21 = passSteps21 * 0.01;
var headOn21 = 2 * contact21 / (2 * meetRules21.Travel.BaseKmPerDay);
Require(passEvents21.Any(e => e.Kind == "meet_passed") && Gap21(b21) > contact21 && Math.Abs(passDays21 - headOn21) <= 0.021 &&
    b21.Cash == cashB21 && b21.CargoCount == cargoB21 && b21.Rivals[0].Sim.CargoCount == rivalCargoB21 && b21.LastSeen.Count == newsB21,
    $"No choice until out of reach lets the rival pass, its offer unanswered ({passDays21:F2} days ≈ {headOn21:F2}, gap {Gap21(b21):F1} km)");
// Turning the rival's offer down: it judges again whether to take by force; with nothing worth taking it goes on.
var b2 = Road21(2101);
Step21(b2, (w, ev) => ev.Any(e => e.Kind == "meet"));
var newsB2 = b2.LastSeen.Count;
Require(b2.ResolveMeet("pass") && b2.DrainEvents().Select(e => e.Kind).SequenceEqual(new[] { "meet_declined", "meet_pass" }) &&
    b2.LastSeen.Count == newsB2, "Declining the rival's offer: nothing is shared and the rival goes on");
// (4) Robbing by level (user decision 2026-12-10): easy never robs; normal only a much weaker caravan with dear goods;
// hard and master reckon like the player and rob when likely to win and it pays. Player power 7 (1 person, 5 horses).
bool Robs21(string level, string good, int units, int rivalHorses)
{
    var w = new Simulation(meetRules21 with { Rivals = live.WithRivalDifficulty(level).Rivals }, "kornfeld", 2110);
    w.DebugCargo(good, units);
    var rv = w.Rivals[0];
    rv.Sim.DebugHorses(rivalHorses);
    return rv.WouldRob(w, rv.Sim.Power / (w.Power + rv.Sim.Power), share21);
}
var dear21 = meetRules21.RivalMeet.DearBase; var weak21 = meetRules21.RivalMeet.WeakWin; var calc21 = meetRules21.RivalMeet.CalcWin;
Require(meetRules21.Goods["sword"].Base >= dear21 && meetRules21.Goods["grain"].Base < dear21 && 42.0 / 49 >= weak21 && 22.0 / 29 < weak21 &&
    12.0 / 19 >= calc21 && 5.0 / 12 < calc21, "Test cases straddle the draft lines (dear goods, much weaker, likely to win)");
var robTable21 = new[]
{
    ("easy", "sword", 40, false), ("easy", "grain", 40, false),
    ("normal", "sword", 40, true), ("normal", "grain", 40, false), ("normal", "sword", 20, false),
    ("hard", "grain", 10, true), ("hard", "grain", 3, false), ("hard", "sword", 40, true),
    ("master", "grain", 10, true), ("master", "grain", 3, false),
};
foreach (var (level, good, horses, robs) in robTable21)
    Require(Robs21(level, good, 20, horses) == robs,
        $"{level} rival with {horses} horses meeting a 5-horse player carrying 20 {good}: robs = {robs}");
// A normal rival robs a much weaker player with dear goods at once: no choice is left, the winner takes the loser's
// goods (as many as fit, dearest first) and the loser loses a day.
var c21 = Road21(2102, swords: 20);
c21.Rivals[0].Sim.DebugHorses(40);
var rivalCargoC21 = c21.Rivals[0].Sim.CargoCount;
var ambush21 = Step21(c21, (w, ev) => ev.Any(e => e.Kind == "meet"));
var fight21 = ambush21.Single(e => e.Kind is "meet_won" or "meet_lost");
Require(ambush21.Any(e => e.Kind == "meet_ambush") && c21.PendingMeet is null && fight21.Amount == 0,
    "A normal rival robs a much weaker player carrying dear goods at once (no choice left)");
if (fight21.Kind == "meet_lost")
    Require(fight21.Units == 20 && c21.CargoCount == 0 && c21.Rivals[0].Sim.CargoCount == rivalCargoC21 + 20 && c21.StallDays == 1,
        $"Losing to the rival: all 20 swords go to it (room {c21.Rivals[0].Sim.Capacity - rivalCargoC21}) and the player loses a day");
else
    Require(fight21.Units == 0 && c21.CargoCount == 20 && c21.Rivals[0].Sim.StallDays == 1,
        "The rival lost: the full player has no room to take anything, the rival loses a day");
Require(c21.Rivals[0].Books.Entries.Any(e => e.Kind == "meet" && e.Subject == "rob") &&
    c21.Rivals[0].Books.Entries.Any(e => e.Kind is "rob_won" or "rob_lost" && e.Subject == "rival"),
    "The rival's books record the robbery it chose and how it ended");
// A full rival has no room, so it does not rob.
var d21 = new Simulation(meetRules21 with { Rivals = live.WithRivalDifficulty("hard").Rivals }, "kornfeld", 2103);
d21.DebugCargo("sword", 20);
var dRival21 = d21.Rivals[0];
dRival21.Sim.DebugSetCash(1_000_000m);
dRival21.Sim.DebugHorses(40);
foreach (var gd in meetRules21.Goods.Keys.Where(gd => d21.Market.CanBuy(dRival21.Sim.CityId, gd)))
    dRival21.Sim.Trade(gd, true, dRival21.Sim.Capacity - dRival21.Sim.CargoCount);
Require(dRival21.Sim.CargoCount == dRival21.Sim.Capacity, $"The rival fills up ({dRival21.Sim.CargoCount}/{dRival21.Sim.Capacity})");
Require(!dRival21.WouldRob(d21, 0.99, share21) && Simulation.LootPicks(dRival21.Sim, d21, share21).Count == 0,
    "A full rival does not rob (no room), and a full player can take nothing");
// (5) The player robs: over many fights the player wins my ÷ (my + rival) power of them (20-horse rival: 7 ÷ 29).
var e21 = Road21(2104, grain: 8);
e21.Rivals[0].Sim.DebugHorses(20);
var wins21 = 0; var fights21 = 0; var moved21 = true;
for (var n = 0; n < 700; n++)
{
    Require(e21.DebugRivalAhead(0, 2), "Rival next to the player");
    var roomMe = e21.Capacity - e21.CargoCount; var roomThem = e21.Rivals[0].Sim.Capacity - e21.Rivals[0].Sim.CargoCount;
    var myCargo = e21.CargoCount; var theirCargo = e21.Rivals[0].Sim.CargoCount;
    e21.AdvanceTime(0.001);
    if (e21.PendingMeet is not null) e21.ResolveMeet("rob");
    foreach (var ev in e21.DrainEvents().Where(x => x.Kind is "meet_won" or "meet_lost"))
    {
        fights21++;
        if (ev.Kind == "meet_won") wins21++;
        var expect = ev.Kind == "meet_won" ? Math.Min(roomMe, (int)Math.Floor(theirCargo * share21)) : Math.Min(roomThem, (int)Math.Floor(myCargo * share21));
        moved21 &= ev.Units == expect;
    }
}
var odds21 = e21.Power / (e21.Power + e21.Rivals[0].Sim.Power);
Require(fights21 >= 600 && Math.Abs((double)wins21 / fights21 - odds21) < 0.05 && moved21,
    $"Robbing is a fight by power: won {wins21}/{fights21} = {(double)wins21 / fights21:P1} vs {odds21:P1}; the winner always took min(room, cargo × {share21})");
Require(Math.Abs(e21.Rivals[0].Books.Opening + e21.Rivals[0].Books.Booked - e21.Rivals[0].Sim.Cash) < 0.01m,
    "Fights move goods, not money: the rival's books still balance");
// (6) Save and load in the middle of a meeting continue the same way.
var f21 = Road21(2101);
Step21(f21, (w, ev) => ev.Any(e => e.Kind == "meet"));
var json21 = f21.Save();
var g21 = Simulation.Load(meetRules21, json21);
Require(f21.PendingMeet is not null && g21.PendingMeet == f21.PendingMeet && g21.Save() == json21, "Save keeps the meeting");
f21.AdvanceTime(0.7); g21.AdvanceTime(0.7);
Require(f21.Save() == g21.Save() && f21.PendingMeet is null, "A loaded meeting continues the same way (passed after 0.7 day)");
// (7) Offline: the player makes no choice, so every rival met is let pass; the rival still judges.
var h21 = Road21(2105);
var offline21 = h21.CatchUp(1);
var offEvents21 = h21.DrainEvents();
Require(offEvents21.Count(e => e.Kind == "meet") == 1 && offEvents21.Any(e => e.Kind == "meet_passed") && h21.PendingMeet is null,
    "Offline the player lets the rival pass");
// Measurement for RESULT.md (not a rule): for a year a 5-horse player shuttles grain Kornfeld → Tiel and the dearest
// good Tiel sells back, never choosing (every rival is let pass). How often do they meet, and what does each level do?
string Shuttle21(string level)
{
    var w = new Simulation(meetRules21 with { Rivals = live.WithRivalDifficulty(level).Rivals,
        Player = meetRules21.Player with { StartingCash = 5_000m } }, "kornfeld", 2106);
    var back = meetRules21.Goods.Keys.Where(gd => w.Market.CanBuy("tiel", gd)).OrderByDescending(gd => meetRules21.Goods[gd].Base).First();
    var count = new Dictionary<string, int>();
    var lost = 0;
    for (var day = 0; day < 360 && !w.Bankrupt; day++)
    {
        if (w.Destination is null)
        {
            foreach (var gd in meetRules21.Goods.Keys.Where(gd => w.Quantity(gd) > 0 && gd != "grain"))
                w.Trade(gd, false, w.Quantity(gd));
            var buy = w.CityId == "kornfeld" ? "grain" : back;
            if (w.CityId == "tiel") w.Trade("grain", false, Math.Max(0, w.Quantity("grain") - 2));
            w.Trade(buy, true, w.Capacity - w.CargoCount);
            w.BeginTravel(w.CityId == "kornfeld" ? "tiel" : "kornfeld");
        }
        w.AdvanceDay();
        foreach (var ev in w.DrainEvents().Where(x => x.Kind.StartsWith("meet", StringComparison.Ordinal)))
        {
            count[ev.Kind] = count.GetValueOrDefault(ev.Kind) + 1;
            if (ev.Kind == "meet_lost") lost += ev.Units;
        }
    }
    return $"{level}: met {count.GetValueOrDefault("meet")}, robbed {count.GetValueOrDefault("meet_ambush")} " +
        $"(lost {count.GetValueOrDefault("meet_lost")} fights, {lost} goods), offers {count.GetValueOrDefault("meet_offer")}, " +
        $"rival {w.Rivals[0].Sim.Animals} horses (back load {back} {meetRules21.Goods[back].Base})";
}
var shuttleText21 = string.Join("; ", new[] { "easy", "normal", "hard", "master" }.Select(Shuttle21));
Console.WriteLine($"PASS 21 Rival caravans: same clock as the player, meet within {contact21} km on one road (met at {gapAtMeet21:F1} km), " +
    $"rival offers to share with the empty player → shared {newer21} in / {theirNew21} out, a rival that would give more turns the offer down → fight for news and goods ({refusedFight21.Kind}, news {newsEv21.Units}), " +
    $"no choice → passed after {passDays21:F2} days, declining its offer → it goes on, robbing by level (easy never, normal weak + dear only, hard/master likely win + pays: {robTable21.Length} cases), " +
    $"normal rival robs a weak player with swords ({fight21.Kind}, {fight21.Units} goods), a full rival does not rob, " +
    $"player robbing won {wins21}/{fights21} ({(double)wins21 / fights21:P1} vs {odds21:P1}), save/load mid-meeting, offline lets pass. Measured, a year of shuttling with no choices — {shuttleText21}.");

// ── 22 상행 원칙 (user decisions 2026-12-10, GROWTH.md 1.1) ────────────────────────────────────────
// One default policy for the player's own caravan: loss (avoid / allow), monsters (always_flee / fight_if_likely /
// always_fight) and rival caravans (ignore / share_ok / attack). Offline (nobody choosing) monsters and rival meetings
// nobody answered follow it; a button pressed on screen comes first; rival companies keep their own rules.
var pr22 = live.PolicyRules!;
var startPolicy22 = new Simulation(live, "kornfeld", 2201).Policy;
Require(startPolicy22 == new TradePolicy("avoid", "always_flee", "ignore") && pr22.Start == startPolicy22,
    $"Start values 손실 회피 · 무조건 회피 · 무시 (got {startPolicy22})");
string[] Ids22(string row) => pr22.Rows.Single(r => r.Id == row).Values.Select(v => v.Id).ToArray();
string[] Names22(string row) => pr22.Rows.Single(r => r.Id == row).Values.Select(v => v.Name).ToArray();
Require(pr22.Rows.Select(r => r.Id).SequenceEqual(new[] { "loss", "monster", "rival" }) &&
    Ids22("loss").SequenceEqual(new[] { "avoid", "allow" }) && Names22("loss").SequenceEqual(new[] { "손실 회피", "손실 허용" }) &&
    Ids22("monster").SequenceEqual(new[] { "always_flee", "fight_if_likely", "always_fight" }) &&
    Names22("monster").SequenceEqual(new[] { "무조건 회피", "가능하다면 공격", "무조건 공격" }) &&
    Ids22("rival").SequenceEqual(new[] { "ignore", "share_ok", "attack" }) && Names22("rival").SequenceEqual(new[] { "무시", "정보 공유는 허락", "공격" }) &&
    pr22.Rows[1].Name == "적 조우 시 대응" && pr22.Rows[2].Name == "라이벌 상단 조우 시 대응" && pr22.FightMinWin == 0.5,
    "Rows, values and names as in GROWTH 1.1; fight if likely and attack at a win chance of 50%");
// The window's arrows step through a row; at either end they wrap round when the data says so (draft).
var arrows22 = new Simulation(live, "kornfeld", 2202);
var left22 = arrows22.CyclePolicy("loss", -1);
var monsterSteps22 = new[] { arrows22.CyclePolicy("monster", 1), arrows22.CyclePolicy("monster", 1), arrows22.CyclePolicy("monster", 1) };
Require(left22 == (pr22.Wrap ? "allow" : "avoid") && arrows22.Policy.Loss == left22 &&
    monsterSteps22.SequenceEqual(new[] { "fight_if_likely", "always_fight", pr22.Wrap ? "always_flee" : "always_fight" }) &&
    !arrows22.SetPolicy("monster", "run_away") && !arrows22.SetPolicy("weather", "sunny") && arrows22.Policy.Monster == monsterSteps22[2],
    $"Arrows step through the values (wrap {pr22.Wrap}): loss ← {left22}, monster → {string.Join(" → ", monsterSteps22)}; unknown values are refused");
// Monsters offline: with an encounter every day (chance 1.0) the first day on the dangerous Lamarche road meets a small,
// medium or large monster. Start power 7: win chance small 7/11 = 64%, medium 7/19 = 37%, large 7/37 = 19%.
var tierOf22 = rules.Encounters.Tiers.ToDictionary(t => t.Value.Name, t => t.Key);
bool Fought(string kind) => kind is "fight_won" or "fight_lost";
(string Tier, string Outcome, Simulation World) Auto22(string monster, ulong seed, int horses = 5, string potion = "")
{
    var w = new Simulation(risky, "kornfeld", seed);
    Require(w.SetPolicy("monster", monster), "Set the monster row");
    if (horses != 5) w.DebugHorses(horses);
    if (potion.Length > 0) Require(w.BuyPotion(potion) == PurchaseFailure.None, $"Buy a {potion} potion");
    Require(w.BeginTravel("lamarche"), "Set out on the dangerous road");
    w.CatchUp(1);    // offline: nobody chooses
    var ev = w.DrainEvents();
    var met = ev.FirstOrDefault(e => e.Kind is "encounter" or "monster_avoided");
    var done = ev.FirstOrDefault(e => Fought(e.Kind) || e.Kind is "fled" or "potion_used" or "monster_avoided");
    Require(met is not null && done is not null && w.PendingEncounter is null, $"Day 1 offline meets a monster and settles it (seed {seed})");
    return (tierOf22[met!.Detail], done!.Kind, w);
}
var met22 = new Dictionary<string, Dictionary<string, int>>();
foreach (var monster in Ids22("monster"))
{
    met22[monster] = new();
    for (ulong seed = 1; seed <= 40; seed++)
    {
        var (tier, outcome, w) = Auto22(monster, seed);
        met22[monster][tier] = met22[monster].GetValueOrDefault(tier) + 1;
        var win = w.WinChance(tier);
        var fight = monster == "always_fight" || (monster == "fight_if_likely" && win >= pr22.FightMinWin);
        Require(fight ? Fought(outcome) : outcome == "fled",
            $"{monster}: a {tier} monster (win {win:P0}) must be {(fight ? "fought" : "fled from")}, got {outcome} (seed {seed})");
    }
}
Require(met22.Values.All(m => m.Count == 3), "Every policy met all three tiers (both branches of fight_if_likely)");
// The size rule stays: at power 42 (40 horses) small and medium monsters step aside even under 무조건 공격.
var aside22 = 0; var large22 = 0;
for (ulong seed = 1; seed <= 20; seed++)
{
    var (tier, outcome, _) = Auto22("always_fight", seed, horses: 40);
    if (tier == "large") { large22++; Require(Fought(outcome), $"Power 42: the large monster is fought (got {outcome})"); }
    else { aside22++; Require(outcome == "monster_avoided", $"Power 42: a {tier} monster steps aside (got {outcome})"); }
}
Require(aside22 > 0 && large22 > 0, "Power 42 met monsters that step aside and large ones");
// On screen the policy does not choose: the encounter waits for the player.
var screen22 = new Simulation(risky, "kornfeld", 2203);
Require(screen22.SetPolicy("monster", "always_fight") && screen22.BeginTravel("tiel"), "Set out on screen");
screen22.AdvanceTime(1);
Require(screen22.PendingEncounter is not null && !screen22.DrainEvents().Any(e => Fought(e.Kind) || e.Kind is "fled" or "potion_used"),
    "On screen the encounter waits for the player's choice whatever the policy");
// Rival caravans (RIVALS 3.6). Road21: the player sets out for Tiel and the rival comes the other way 30 km ahead. With
// nothing worth robbing, the rival offers to share news (it learns Kornfeld and gives Eisenburg).
List<SimEvent> Meet22(Simulation w, bool offline)
{
    w.AutoResolve = offline;
    var all = Step21(w, (x, ev) => ev.Any(e => e.Kind == "meet"));
    if (!offline) all.AddRange(Step21(w, (x, ev) => x.PendingMeet is null));   // no button pressed until out of reach
    return all;
}
string[] Kinds22(List<SimEvent> ev) => ev.Where(e => e.Kind.StartsWith("meet", StringComparison.Ordinal)).Select(e => e.Kind).ToArray();
var ig22 = Road21(2101);
var igNews22 = ig22.LastSeen.Count;
var igEv22 = Meet22(ig22, offline: true);
Require(Kinds22(igEv22).SequenceEqual(new[] { "meet", "meet_offer", "meet_passed" }) && igEv22.Single(e => e.Kind == "meet_passed").Item == "ignore" &&
    ig22.PendingMeet is null && ig22.LastSeen.Count == igNews22,
    $"ignore: the rival is let pass and its offer stays unanswered ({string.Join(", ", Kinds22(igEv22))})");
var so22 = Road21(2101);
Require(so22.SetPolicy("rival", "share_ok"), "share_ok");
var soEv22 = Meet22(so22, offline: true);
Require(Kinds22(soEv22).SequenceEqual(new[] { "meet", "meet_offer", "meet_policy", "meet_shared" }) && soEv22.Single(e => e.Kind == "meet_policy").Units == 1 &&
    so22.LastSeen.ContainsKey("eisenburg") && so22.Rivals[0].Sim.LastSeen.ContainsKey("kornfeld"),
    $"share_ok: the rival's offer is taken up ({string.Join(", ", Kinds22(soEv22))})");
// The rival saw two more cities: it would give 3 and learn 1, so it makes no offer and turns ours down.
var sr22 = Road21(2101);
Require(sr22.SetPolicy("rival", "share_ok"), "share_ok");
sr22.Rivals[0].Sim.DebugRemember("tiel");
sr22.Rivals[0].Sim.DebugRemember("salzbrueck");
var srNews22 = sr22.LastSeen.Count;
var srEv22 = Meet22(sr22, offline: true);
Require(Kinds22(srEv22).SequenceEqual(new[] { "meet", "meet_policy", "meet_refused", "meet_pass" }) && srEv22.Single(e => e.Kind == "meet_policy").Units == 0 &&
    sr22.LastSeen.Count == srNews22 && !sr22.Rivals[0].Sim.LastSeen.ContainsKey("kornfeld") && sr22.PendingMeet is null,
    $"share_ok: we offer first; refused → let pass, nothing shared ({string.Join(", ", Kinds22(srEv22))})");
var at22 = Road21(2101);
Require(at22.SetPolicy("rival", "attack"), "attack");
at22.DebugHorses(20);   // power 22 against the rival's 7: win 22/29 = 76%
var atWin22 = at22.Power / (at22.Power + at22.Rivals[0].Sim.Power);
var atEv22 = Meet22(at22, offline: true);
var atFight22 = atEv22.Single(e => e.Kind is "meet_won" or "meet_lost");
Require(Kinds22(atEv22).Take(3).SequenceEqual(new[] { "meet", "meet_offer", "meet_policy" }) && atFight22.Amount == 1 && at22.PendingMeet is null &&
    atWin22 >= pr22.FightMinWin, $"attack: rob when the win chance is at least 50% ({atWin22:P0} → {atFight22.Kind})");
var aw22 = Road21(2101);
Require(aw22.SetPolicy("rival", "attack"), "attack");
aw22.Rivals[0].Sim.DebugHorses(20);   // the player's 7 against 22: win 7/29 = 24%
var awWin22 = aw22.Power / (aw22.Power + aw22.Rivals[0].Sim.Power);
var awEv22 = Meet22(aw22, offline: true);
Require(!awEv22.Any(e => e.Kind is "meet_won" or "meet_lost" or "meet_policy") && awEv22.Single(e => e.Kind == "meet_passed").Item == "attack" &&
    awWin22 < pr22.FightMinWin, $"attack: below 50% ({awWin22:P0}) the rival is let pass (draft)");
// A rival that chooses to rob fights at once, whatever the policy (as in test 21: normal rival, 40 horses, 20 swords).
foreach (var policy in Ids22("rival"))
{
    var rb = Road21(2102, swords: 20);
    Require(rb.SetPolicy("rival", policy), policy);
    rb.Rivals[0].Sim.DebugHorses(40);
    var rbEv = Meet22(rb, offline: true);
    Require(rbEv.Any(e => e.Kind == "meet_ambush") && rbEv.Single(e => e.Kind is "meet_won" or "meet_lost").Amount == 0 &&
        !rbEv.Any(e => e.Kind == "meet_policy") && rb.PendingMeet is null, $"{policy}: the rival robs first and the fight happens");
}
// On screen with no button pressed until out of reach the policy acts; a button pressed comes first.
var on22 = Road21(2101);
Require(on22.SetPolicy("rival", "share_ok"), "share_ok");
var onEv22 = Meet22(on22, offline: false);
Require(Kinds22(onEv22).SequenceEqual(new[] { "meet", "meet_offer", "meet_policy", "meet_shared" }) && on22.LastSeen.ContainsKey("eisenburg"),
    $"On screen, no choice until out of reach: the policy acts ({string.Join(", ", Kinds22(onEv22))})");
var bt22 = Road21(2101);
Require(bt22.SetPolicy("rival", "attack"), "attack");
bt22.DebugHorses(20);
Step21(bt22, (w, ev) => ev.Any(e => e.Kind == "meet"));
Require(bt22.PendingMeet is { Stage: "open" } && bt22.ResolveMeet("pass"), "The player answers on screen: let it pass");
var btEv22 = bt22.DrainEvents().ToList();
btEv22.AddRange(Step21(bt22, (w, ev) => w.Rivals[0].Sim.Spot is null || Math.Abs(Gap21(w)) > contact21));
Require(!btEv22.Any(e => e.Kind is "meet_policy" or "meet_won" or "meet_lost") && btEv22.Any(e => e.Kind == "meet_pass"),
    "A button pressed on screen comes first: no fight although the policy says attack and the win chance is 76%");
// Rival companies have no 상행 원칙 and keep their rule against monsters (fight at a win chance of 50% or more): two
// worlds that differ only in the player's monster row give the rival the same four months, fights and flights alike.
Require(!ig22.Rivals[0].Sim.SetPolicy("monster", "always_fight") && ig22.Rivals[0].Sim.CyclePolicy("rival", 1) is null,
    "A rival has no 상행 원칙 to set");
string RivalMonths22(string monster)
{
    var w = new Simulation(risky with { Rivals = live.Rivals, Player = risky.Player with { StartingCash = 1_000_000m } }, "kornfeld", 2204);
    Require(w.SetPolicy("monster", monster), "Set the player's monster row");
    for (var day = 0; day < 120; day++) w.AdvanceDay();
    return string.Join(";", w.Rivals[0].Books.Entries.Select(e => $"{e.Day}|{e.Kind}|{e.Subject}|{e.Units}|{e.Amount}"));
}
var rivalFlee22 = RivalMonths22("always_flee");
var rivalFight22 = RivalMonths22("always_fight");
var rivalFights22 = Regex.Matches(rivalFlee22, @"\|fight_(won|lost)\|").Count;
var rivalFled22 = Regex.Matches(rivalFlee22, @"\|fled\|").Count;
Require(rivalFlee22 == rivalFight22 && rivalFights22 > 0 && rivalFled22 > 0,
    $"The rival fights and flees by its own rule whatever the player's policy ({rivalFights22} fights, {rivalFled22} flights in 120 days)");
Console.WriteLine($"PASS 22 상행 원칙: start {startPolicy22.Loss}/{startPolicy22.Monster}/{startPolicy22.Rival}, rows and names as GROWTH 1.1, arrows wrap (loss ← {left22}); " +
    $"offline monsters by policy over 40 seeds each (always_flee flees, fight_if_likely fights only at ≥ 50% = small 64%, always_fight fights; tiers met " +
    $"{string.Join("/", met22["always_flee"].OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Value}"))}), power 42: {aside22} stepped aside, {large22} large fought; on screen the encounter waits; " +
    $"rivals offline: ignore → passed unanswered, share_ok → offer taken up / ours refused → let pass, attack → robbed at {atWin22:P0} ({atFight22.Kind}), passed at {awWin22:P0}; " +
    $"a robbing rival fights under every policy; on screen no choice → policy, a pressed button comes first; rival unaffected ({rivalFights22} fights, {rivalFled22} flights, same in both worlds).");

// ── 23 마물 퇴치 포션 (user decisions 2026-12-10, MONSTERS.md 4) ───────────────────────────────────
// The general store is the player's own: small, medium and large potions. Spend one to flee from a monster it covers
// without losing goods or days; offline it is spent only when the policy flees. Prices and covers are drafts (data).
var store23 = live.Store!;
Require(store23.Potions.Select(p => p.Id).SequenceEqual(new[] { "small", "medium", "large" }), "Three potions: for small, medium and large monsters");
decimal Price23(string id) => store23.Potions.Single(p => p.Id == id).Price;
var shop23 = new Simulation(rules with { Rivals = live.Rivals, Encounters = calm.Encounters }, "kornfeld", 2301);
var cash23 = shop23.Cash; var cargo23 = shop23.CargoCount; var room23 = shop23.Capacity;
foreach (var p in store23.Potions) Require(shop23.BuyPotion(p.Id) == PurchaseFailure.None, $"Buy a {p.Id} potion in Kornfeld");
var allPrices23 = store23.Potions.Sum(p => p.Price);
Require(shop23.Cash == cash23 - allPrices23 && shop23.CargoCount == cargo23 && shop23.Capacity == room23 &&
    store23.Potions.All(p => shop23.PotionCount(p.Id) == 1) && shop23.PotionOffers().Count == store23.Potions.Length,
    $"Buying costs only money ({string.Join(" + ", store23.Potions.Select(p => p.Price.ToString("F0")))}) and takes no cargo space");
Require(shop23.BeginTravel("tiel") && shop23.BuyPotion("small") == PurchaseFailure.InTransit && shop23.PotionCount("small") == 1 &&
    shop23.Cash == cash23 - allPrices23, "No store on the road");
var rivalSim23 = shop23.Rivals[0].Sim;
Require(rivalSim23.BuyPotion("small") == PurchaseFailure.NoFacility && rivalSim23.PotionOffers().Count == 0 && rivalSim23.Potions.Count == 0 &&
    !rivalSim23.DebugSetPotions("large", 1) && rivalSim23.CoveringPotion("small") is null && rivalSim23.Cash == live.Player.StartingCash,
    "The general store is the player's own: a rival can neither buy nor carry nor use potions");
Require(shop23.BuyPotion("dragon") == PurchaseFailure.NoFacility, "Only the store's potions");
var broke23 = new Simulation(rules, "kornfeld", 2302);
broke23.DebugSetCash(-1m);
var negative23 = broke23.BuyPotion("small");
broke23.DebugSetCash(Price23("small") - 1);
var short23 = broke23.BuyPotion("small");
Require(negative23 == PurchaseFailure.NegativeCash && short23 == PurchaseFailure.NoCash && broke23.PotionCount("small") == 0 &&
    debtor.Bankrupt && debtor.BuyPotion("small") == PurchaseFailure.Bankrupt,
    "Like any purchase but trading: not in debt, not below zero after buying, not when bankrupt (GROWTH 3.2)");
// On screen: the cheapest potion that covers the monster. Carrying a small and a large one, a medium monster takes the
// large potion and a small monster the small one. No eating and no random encounters: goods and days are the potion's.
var cover23 = new Simulation(routeRules, "kornfeld", 2303);
var twin23 = new Simulation(routeRules, "kornfeld", 2303);
foreach (var w in new[] { cover23, twin23 }) Require(w.Trade("grain", true, 20).Units == 20, "Fill up with 20 grain");
Require(cover23.BuyPotion("small") == PurchaseFailure.None && cover23.BuyPotion("large") == PurchaseFailure.None, "Buy a small and a large potion");
foreach (var w in new[] { cover23, twin23 })
{
    Require(w.BeginTravel("tiel"), "Set out for Tiel (4 days)");
    w.AdvanceTime(1);
}
Require(cover23.TriggerEncounter("medium") && cover23.CoveringPotion("medium")?.Id == "large", "A medium monster: the large potion is the cheapest that covers it");
var daysLeft23 = cover23.TravelDaysLeft;
Require(cover23.FleeWithPotion() && cover23.PendingEncounter is null && cover23.PotionCount("large") == 0 && cover23.PotionCount("small") == 1 &&
    cover23.CargoCount == 20 && cover23.StallDays == 0 && cover23.TravelDaysLeft == daysLeft23, "The large potion goes; no goods and no day lost");
var used23 = cover23.DrainEvents().Where(e => e.Kind != "encounter").ToList();
Require(used23.Count == 1 && used23[0].Kind == "potion_used" && used23[0].Item == "large" && used23[0].Units == 0 && used23[0].Detail == rules.Encounters.Tiers["medium"].Name,
    "One potion_used event: the large potion, none left");
Require(cover23.TriggerEncounter("small") && cover23.CoveringPotion("small")?.Id == "small" && cover23.FleeWithPotion() &&
    cover23.PotionCount("small") == 0 && cover23.CargoCount == 20 && cover23.StallDays == 0, "A small monster: the small potion");
foreach (var w in new[] { cover23, twin23 }) w.AdvanceTime(3);
Require(cover23.CityId == "tiel" && twin23.CityId == "tiel" && cover23.Day == 4 && twin23.Day == 4 && cover23.Quantity("grain") == 20,
    "Two potion flights cost no day: it arrives on day 4 like a twin that met nothing, with all 20 grain");
var bare23 = new Simulation(routeRules, "kornfeld", 2304);
Require(bare23.BuyPotion("small") == PurchaseFailure.None && bare23.BeginTravel("tiel"), "Carry only a small potion");
bare23.AdvanceTime(1);
Require(bare23.TriggerEncounter("medium") && bare23.CoveringPotion("medium") is null && !bare23.FleeWithPotion() &&
    bare23.PendingEncounter is not null && bare23.PotionCount("small") == 1, "No potion covers a medium monster: no potion choice");
// Offline a potion is spent only when the policy flees; with none that covers the monster it flees the ordinary way.
var offline23 = new Dictionary<string, int>();
foreach (var monster in Ids22("monster"))
    foreach (var potion in new[] { "small", "large" })
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var (tier, outcome, w) = Auto22(monster, seed, potion: potion);
            var flees = monster == "always_flee" || (monster == "fight_if_likely" && w.WinChance(tier) < pr22.FightMinWin);
            var covers = store23.Potions.Single(p => p.Id == potion).Covers.Contains(tier);
            var expect = !flees ? "fight" : covers ? "potion_used" : "fled";
            Require(expect == "fight" ? Fought(outcome) : outcome == expect,
                $"{monster} carrying a {potion} potion: a {tier} monster → {expect}, got {outcome} (seed {seed})");
            Require(w.PotionCount(potion) == (outcome == "potion_used" ? 0 : 1) && (outcome != "potion_used" || w.StallDays == 0),
                $"The potion is spent only when used, and then no day is lost ({monster}, {potion}, {tier})");
            offline23[$"{monster}/{potion}/{expect}"] = offline23.GetValueOrDefault($"{monster}/{potion}/{expect}") + 1;
        }
Require(offline23.Keys.Count(k => k.EndsWith("/potion_used", StringComparison.Ordinal)) == 3 && offline23.ContainsKey("always_flee/small/fled") &&
    !offline23.Keys.Any(k => k.StartsWith("always_fight/", StringComparison.Ordinal) && !k.EndsWith("/fight", StringComparison.Ordinal)),
    "Offline cases covered: potion used (always_flee small/large, fight_if_likely large), ordinary flight without a covering potion, never under always_fight");
// Save → load → save keeps the policy and the potions byte for byte, and both continue the same way offline.
var keep23 = new Simulation(risky, "kornfeld", 2305);
Require(keep23.SetPolicy("loss", "allow") && keep23.SetPolicy("monster", "fight_if_likely") && keep23.SetPolicy("rival", "share_ok"), "Set every row");
foreach (var id in new[] { "small", "small", "medium", "large" }) Require(keep23.BuyPotion(id) == PurchaseFailure.None, $"Buy a {id} potion");
Require(keep23.BeginTravel("lamarche"), "Set out");
keep23.AdvanceTime(0.5);
var json23 = keep23.Save();
var load23 = Simulation.Load(risky, json23);
Require(load23.Save() == json23 && load23.Policy == keep23.Policy && load23.Policy == new TradePolicy("allow", "fight_if_likely", "share_ok") &&
    load23.PotionCount("small") == 2 && load23.PotionCount("medium") == 1 && load23.PotionCount("large") == 1,
    "Save → load → save is byte-equal and keeps the policy and the potions");
var carried23 = keep23.Potions.Values.Sum();
keep23.CatchUp(20); load23.CatchUp(20);
var spent23 = carried23 - keep23.Potions.Values.Sum();
Require(keep23.Save() == load23.Save() && spent23 > 0, $"Both continue the same way for 20 offline days ({spent23} potions spent)");
var oldSave23 = System.Text.Json.Nodes.JsonNode.Parse(json23)!.AsObject();
Require(oldSave23.Remove("Policy") && oldSave23.Remove("Potions"), "Strip the new fields");
var old23 = Simulation.Load(risky, oldSave23.ToJsonString());
Require(old23.Policy == risky.PolicyRules!.Start && old23.Potions.Count == 0, "A save from before P2d-1 loads with the start policy and no potions");
Console.WriteLine($"PASS 23 Potions: three kinds, buying costs only money ({allPrices23:F0} for one of each), no cargo space, not on the road, not in debt or bankrupt, never for a rival; " +
    $"on screen the cheapest covering potion (medium → large, small → small), no goods or day lost (arrived day 4 like the twin), no choice without a covering potion; " +
    $"offline only when the policy flees ({string.Join(", ", offline23.OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Value}"))}); save round-trip with policy and potions, " +
    $"20 offline days identical ({spent23} potions spent), an older save loads with the start values.");

// ── 24 식료품 손해 판매 (user decisions 2026-12-10, ECONOMY.md 3.2) ─────────────────────────────────
// Food may be sold below its cost when the seller allows it (the 손실 허용 policy, a manual sale order, a sale in the
// market the player confirmed). By default the old rule holds. No eating and no encounters, so the lots stay whole.
var seller24 = new Simulation(routeRules, "kornfeld", 2401);
var firstUnit24 = seller24.Quote("grain", true, 1).Total;   // the cheapest lot (each later unit costs a little more)
var bought24 = seller24.Trade("grain", true, 20);
Require(bought24.Units == 20 && bought24.Cost == bought24.Total && seller24.BeginTravel("salzbrueck"), "Buy 20 Kornfeld grain and set out for Salzbrueck");
seller24.AdvanceTime(5);
var m24 = seller24.Market;
Require(seller24.CityId == "salzbrueck" && seller24.Quantity("grain") == 20, "Arrive in Salzbrueck with all 20");
// Other merchants flood Salzbrueck with grain until even the first unit would sell below the cheapest lot.
while (m24.SellPriceAt("salzbrueck", "grain", m24.SellStock("salzbrueck", "grain") + 1) >= (double)firstUnit24 * 0.97)
    m24.AddStock("salzbrueck", "grain", 100);
var stock24 = m24.SellStock("salzbrueck", "grain");
Require(m24.SellPriceAt("salzbrueck", "grain", stock24 + 1) > m24.SellPriceAt("salzbrueck", "grain", stock24 + 20),
    "The price still moves with each unit sold (not on the band floor)");
var cash24 = seller24.Cash;
var blocked24 = seller24.Trade("grain", false, 20);
Require(blocked24.Failure == TradeFailure.Loss && seller24.Quote("grain", false, 0).Failure == TradeFailure.Loss &&
    seller24.Quote("grain", false, 1).Failure == TradeFailure.Loss && seller24.Cash == cash24 && seller24.Quantity("grain") == 20 &&
    m24.SellStock("salzbrueck", "grain") == stock24, "By default food is not sold at a loss (TradeFailure.Loss, nothing changes)");
var allowQ24 = seller24.Quote("grain", false, 20, allowLoss: true);
var proceeds24 = Enumerable.Range(1, 20).Sum(k => (decimal)m24.SellPriceAt("salzbrueck", "grain", stock24 + k));
Require(allowQ24.Allowed && allowQ24.Units == 20 && allowQ24.Total == proceeds24 && allowQ24.Cost == bought24.Total && seller24.Cash == cash24,
    $"Allowed: the quote is the market price unit by unit ({allowQ24.Total:F2} = Σ 20 units) against the lots' cost ({allowQ24.Cost:F2})");
var sold24 = seller24.Trade("grain", false, 20, allowLoss: true);
var loss24 = bought24.Total - sold24.Total;
Require(sold24 == allowQ24 && seller24.Cash == cash24 + proceeds24 && seller24.Quantity("grain") == 0 &&
    m24.SellStock("salzbrueck", "grain") == stock24 + 20 && loss24 > 0 && loss24 == sold24.Cost - sold24.Total,
    $"Sold at a loss: cash +{proceeds24:F2}, loss {loss24:F2} = cost {bought24.Total:F2} − proceeds {proceeds24:F2}");
// Allowing a loss does not sell spoiled food.
var stale24 = new Simulation(routeRules, "kornfeld", 2402);
Require(stale24.Trade("sausage", true, 2).Units == 2, "Buy 2 sausages");
var life24 = routeRules.Goods["sausage"].ShelfLifeDays!.Value;
for (var day = 0; day < life24; day++) stale24.AdvanceDay();
Require(stale24.Trade("sausage", false, 1, allowLoss: true).Failure == TradeFailure.Expired && stale24.Quantity("sausage") == 2,
    "Allowing a loss does not sell expired food");
Console.WriteLine($"PASS 24 Food at a loss: 20 Kornfeld grain (cost {bought24.Total:F2}) in a glutted Salzbrueck — by default refused as Loss with nothing changed; " +
    $"allowed → sold for {sold24.Total:F2} (Σ of the 20 unit prices, avg {sold24.Average:F2}), loss {loss24:F2}; expired food stays unsellable.");

AutoRouteTest.Unlock(live);
AutoRouteTest.Manual(live);
AutoRouteTest.Decision(live);
TransportBatchTest.Run(live);
AutoRouteTest.SaveAndMeasure(live);
AutoRouteFixTest.FoodReserve(live);
AutoRouteFixTest.SellHere(live);
AutoRouteFixTest.ShortageFirst(live);
AutoRouteFixMeasure.Run(live);
ExpansionTest.World(live);
ExpansionTest.Workshop(live);
ExpansionTest.WorkshopMarkets(live);
ExpansionTest.CustomsAndLoot(live);
ExpansionTest.RejectObsoleteSave(live);
ExpansionMeasure.Run(live);
var draftSchedule = configured.Schedule with { Enabled = true };
PerformanceTest.Schedule(live, draftSchedule);
PerformanceTest.CompareYear("schedule", live, live with { Schedule = draftSchedule });
PerformanceTest.CompareYear("npc", live, live with { Schedule = draftSchedule with { FulfillmentDays = 1 } });
PerformanceTest.CompareYear("monthly", live, live with { Schedule = draftSchedule with { NpcDays = 1 } });
var merge = configured.CargoMerge with { Enabled = true };
var offlineSchedule = configured.Schedule with { Enabled = false, OfflineBatch = true };
PerformanceTest.Merge(live, merge);
PerformanceTest.Offline(live, offlineSchedule);
Console.WriteLine("PASS 40 Cargo batches and offline markets: merge boundaries, loss, expiry, physical units, save/load and daily rivals.");
PerformanceTest.CompareYear("merge", live, live with { CargoMerge = merge });
PerformanceTest.CompareYear("offline", live, live with { Schedule = offlineSchedule });
PerformanceTest.CompareYear("combined", live, live with { Schedule = offlineSchedule, CargoMerge = merge });
WarTest.Run(live);
return 0;

static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

/// <summary>Write a rival's books as CSV (Korean names; detail lines, then one line a year).</summary>
static void WriteBooks(string path, RivalCompany rival, Balance rules)
{
    string Name(string id) => rules.Cities.TryGetValue(id, out var c) ? c.Name
        : rules.Goods.TryGetValue(id, out var g) ? g.Name
        : rules.Transport.Breeds.TryGetValue(id, out var b) ? b.Name : id;
    string F(decimal v) => v.ToString("F2", CultureInfo.InvariantCulture);
    var md = rules.Time.GameDaysPerMonth;
    var sb = new System.Text.StringBuilder();
    sb.AppendLine("day,date,kind,city,subject,units,amount,cash");
    foreach (var e in rival.Books.Entries)
        sb.AppendLine(string.Join(",", e.Day, $"{e.Day / md / 12 + 1}년 {e.Day / md % 12 + 1}월 {e.Day % md + 1}일", e.Kind,
            Name(e.City), Name(e.Subject), e.Units, F(e.Amount), F(e.Cash)));
    sb.AppendLine();
    sb.AppendLine("year,trips,sales,purchases,caravan,costs,net,end_cash");
    var books = rival.Books;
    var running = books.Current with { Net = rival.Sim.Cash - books.YearStartCash, EndCash = rival.Sim.Cash };
    foreach (var y in books.Years.Append(running))
        sb.AppendLine(string.Join(",", y.Year + 1, y.Trips, F(y.Sales), F(y.Purchases), F(y.Caravan), F(y.Costs), F(y.Net), F(y.EndCash)));
    File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
}
