using Muyeok.Core;

internal static partial class Exp2Measure
{
    // An output line (not an input warehouse). Keep daily evidence for independent replay checks.
    sealed class Workshop(string level, string city, string good)
    {
        public string Level => level;
        public string City => city;
        public string Good => good;
        public int[] BeforePop { get; } = new int[720];
        public double[] Targets { get; } = new double[720];
        public double[] Made { get; } = new double[720];
        public List<object> Totals { get; } = [];
        double targetSum, madeSum;
        int shortDays, zeroDays;

        public void Before(Market market, int day)
        {
            // Growth rebuilds the city *after* today's production and can change DailyProduction.
            BeforePop[day - 1] = market.Population(city);
            Targets[day - 1] = market.DailyProduction(city, good);
        }

        public void After(Market market, int day)
        {
            var target = Targets[day - 1];
            var made = Made[day - 1] = market.LastProduction(city, good);
            var epsilon = Math.Max(1, target) * 1e-12;
            Check(double.IsFinite(target) && target > 0 && made >= 0 && made <= target + epsilon,
                $"Invalid workshop production: {city}/{good}, day {day}: {made}/{target}");
            targetSum += target;
            madeSum += made;
            // PrepareProduction caps gross Made solely by input availability. Ignore conversion roundoff.
            if (target - made > epsilon) shortDays++;
            if (made == 0) zeroDays++;
            if (day is 360 or 720)
                Totals.Add(new { days = day, target = targetSum, made = madeSum, shortDays, zeroDays });
        }
    }

    static Workshop[] Lines(Balance rules, string level) =>
        (from c in rules.Cities
         from g in c.Value.Prod
         where g.Value > 0 && rules.Processing.ContainsKey(g.Key)
         select new Workshop(level, c.Key, g.Key)).ToArray();
}
