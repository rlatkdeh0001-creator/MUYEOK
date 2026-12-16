using System.Globalization;
using System.Numerics;

namespace Muyeok.Core;

// W2 only. A food threshold is Scale * log10(Product); neither factor is rounded per city.
internal readonly struct WarFoodRatio
{
    private readonly BigInteger _n, _d;
    private static readonly WarFoodRatio Ten = new(10, 1);

    internal WarFoodRatio(BigInteger numerator, BigInteger denominator)
    {
        var gcd = BigInteger.GreatestCommonDivisor(numerator, denominator);
        _n = numerator / gcd;
        _d = denominator / gcd;
    }

    // Compare the digits themselves: even decimal parsing can discard a nonzero suffix.
    private static (string Digits, long Power) Parts(string text)
    {
        int e = text.AsSpan().IndexOfAny('e', 'E');
        int exponent = 0;
        if (e >= 0)
        {
            if (!int.TryParse(text.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
                throw new InvalidDataException("Invalid gauge_threshold_days exponent");
            text = text[..e];
        }
        int point = text.IndexOf('.');
        long power = exponent;
        if (point >= 0)
        {
            power -= text.Length - point - 1;
            text = text.Remove(point, 1);
        }
        var digits = text.TrimEnd('0');
        return (digits.TrimStart('0'), power + text.Length - digits.Length);
    }

    private static (string Digits, long Power) Days(double days) =>
        Parts(days.ToString("G15", CultureInfo.InvariantCulture));

    internal static bool MatchesDays(string raw, double days) => Parts(raw) == Days(days);

    internal static WarFoodRatio Scale(double perDecade, double days, double fraction)
    {
        var p = Parts(perDecade.ToString("R", CultureInfo.InvariantCulture));
        var t = Days(days);
        var f = Parts(fraction.ToString("R", CultureInfo.InvariantCulture));
        var digits = BigInteger.Parse(p.Digits, CultureInfo.InvariantCulture) *
            BigInteger.Parse(t.Digits, CultureInfo.InvariantCulture) * BigInteger.Parse(f.Digits, CultureInfo.InvariantCulture);
        // Only three finite double representations supply this exponent, never arbitrary JSON digits.
        int power = checked((int)(p.Power + t.Power + f.Power));
        var tenPower = BigInteger.Pow(10, Math.Abs(power));
        return power >= 0 ? new(digits * tenPower, 1) : new(digits, tenPower);
    }

    internal bool HasDemand => _n > _d;

    internal double DisplayThreshold(WarFoodRatio scale, double perDecade, double days)
    {
        // Preserve whole decades for the display API too. No decision reads this approximation.
        double decades = BigInteger.Log10(_n) - BigInteger.Log10(_d);
        if (_d.IsOne)
        {
            string digits = _n.ToString(CultureInfo.InvariantCulture);
            if (digits[0] == '1' && digits.AsSpan(1).IndexOfAnyExcept('0') < 0) decades = digits.Length - 1;
        }
        double numerator = decades * (double)scale._n, denominator = (double)scale._d;
        return double.IsFinite(numerator) && double.IsFinite(denominator)
            ? numerator / denominator : decades * perDecade * days;
    }

    internal bool Reached(long units, WarFoodRatio scale) =>
        CompareLogs(Ten, units * scale._d, this, scale._n) >= 0;

    // Compare a*log(x) with b*log(y), for x,y > 1 and positive integer weights.
    internal static int CompareLogs(WarFoodRatio x, BigInteger a, WarFoodRatio y, BigInteger b)
    {
        if (a == b) return (x._n * y._d).CompareTo(y._n * x._d);
        if (x._n == y._n && x._d == y._d) return a.CompareTo(b);
        int kx = x.FloorLog2(), ky = y.FloorLog2();
        if (a * kx >= b * (ky + 1)) return 1;
        if (b * ky >= a * (kx + 1)) return -1;

        var gcd = BigInteger.GreatestCommonDivisor(a, b);
        a /= gcd;
        b /= gcd;
        if (a <= 32 && b <= 32)
        {
            var left = BigInteger.Pow(x._n, (int)a) * BigInteger.Pow(y._d, (int)b);
            var right = BigInteger.Pow(y._n, (int)b) * BigInteger.Pow(x._d, (int)a);
            return left.CompareTo(right);
        }

        // A tie requires reduced numerators (and denominators) to be b-th and a-th
        // powers of a common integer. Test it before refining intervals, without huge powers.
        if (b < x._n.GetBitLength() && a < y._n.GetBitLength() &&
            SamePower(x._n, a, y._n, b) && SamePower(x._d, a, y._d, b)) return 0;

        for (int bits = 64; ; bits = checked(bits * 2))
        {
            var two = HalfLog(2, 1, bits);
            var u = HalfLog(x._n, x._d << kx, bits);
            var v = HalfLog(y._n, y._d << ky, bits);
            if (a * (kx * two.Lo + u.Lo) > b * (ky * two.Hi + v.Hi)) return 1;
            if (a * (kx * two.Hi + u.Hi) < b * (ky * two.Lo + v.Lo)) return -1;
        }
    }

    private int FloorLog2()
    {
        int k = checked((int)(_n.GetBitLength() - _d.GetBitLength()));
        return _n < (_d << k) ? k - 1 : k;
    }

    private static bool SamePower(BigInteger x, BigInteger a, BigInteger y, BigInteger b)
    {
        while (x != y)
        {
            if (x < y) { (x, y) = (y, x); (a, b) = (b, a); }
            if (y.IsOne || a >= b) return false;
            // x^a = y^b with b > a implies y divides x. Cancel y^a and repeat.
            x = BigInteger.DivRem(x, y, out var remainder);
            if (!remainder.IsZero) return false;
            b -= a;
        }
        return x.IsOne || a == b;
    }

    // Outward integer bounds on 2^bits * ln(n/d)/2 for 1 <= n/d <= 2.
    // atanh(z) = sum z^(2i+1)/(2i+1); z <= 1/3, so each step shrinks by > 3 bits.
    private static (BigInteger Lo, BigInteger Hi) HalfLog(BigInteger n, BigInteger d, int bits)
    {
        if (n == d) return (0, 0);
        var num = n - d;
        var den = n + d;
        var lowerPower = (num << bits) / den;
        var upperPower = lowerPower + 1;
        num *= num;
        den *= den;
        BigInteger lo = 0, hi = 0;
        for (int i = 0, odd = 1; i < bits; i += 3, odd += 2)
        {
            lo += lowerPower / odd;
            hi += upperPower / odd + 1;
            lowerPower = lowerPower * num / den;
            upperPower = upperPower * num / den + 1;
        }
        // Scaled tail <= 2^bits * (1/3) * (1/9)^ceil(bits/3) / (1 - 1/9) < 1.
        return (lo, hi + 1);
    }
}