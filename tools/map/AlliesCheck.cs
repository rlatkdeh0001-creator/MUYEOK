using Muyeok.Core;

const string empire = "tiel_empire", north = "north_duchy";
var rules = Balance.Load(args[0]);
var market = new Market(rules, 7);
void Check(bool ok, string why)
{
    if (!ok) throw new InvalidOperationException(why);
}
Check(!rules.Cities.Values.Any(c => c.Realm == north), "Expected a cityless ally");
Check(market.AlliesOf(empire).SequenceEqual(new[] { north }) && market.AlliesOf(north).SequenceEqual(new[] { empire }), "Symmetric initial alliance");
Check(market.AlliesOf("aquitania").Length == 0 && market.AlliesOf("unknown").Length == 0, "Unrelated realms");
Check(!market.TryStartTension(empire, north) && market.TryStartTension("aquitania", empire) && market.TryStartTension(empire, "morkia"), "Actual neighbours only");
for (int i = 0; i <= 510; i++)
{
    Check(market.AlliesOf(empire).SequenceEqual(new[] { north }) && market.AlliesOf(north).SequenceEqual(new[] { empire }), "Stable alliance");
    Check(market.EnemiesOf(north).Length == 0 && market.EnemiesOf(empire).Length == (i < 450 ? 2 : 0), "No automatic involvement");
    if (i < 510) market.AdvanceDay();
}
Console.WriteLine("PASS initial alliance both directions, no auto-entry, through day 510");
