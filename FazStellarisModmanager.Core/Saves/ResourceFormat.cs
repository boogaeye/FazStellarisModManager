using System.Globalization;

namespace FazStellarisModmanager.Core.Saves;

/// <summary>Number formats of the Live Game resources panel. Invariant culture; negatives use the real minus sign (U+2212).</summary>
public static class ResourceFormat
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Stockpiles: whole numbers below 10,000, then K/M/B with one decimal.</summary>
    public static string Compact(double v)
    {
        var a = Math.Abs(v);
        var text = Math.Round(a, 0, MidpointRounding.AwayFromZero) < 10_000 ? a.ToString("N0", Inv) : Suffixed(a);
        return Signed(v, text, "−");
    }

    /// <summary>Signed monthly net: "±0" when it rounds to nothing, one decimal below 100, whole numbers below 10,000.</summary>
    public static string Net(double v)
    {
        if (ResourceView.IsZero(v)) return "±0";
        var a = Math.Abs(v);
        var text = a < 100 ? a.ToString("0.#", Inv) : Math.Round(a, 0, MidpointRounding.AwayFromZero) < 10_000 ? a.ToString("N0", Inv) : Suffixed(a);
        return (v < 0 ? "−" : "+") + text;
    }

    /// <summary>Hover text: the exact amount with one decimal.</summary>
    public static string Exact(double v) => Signed(v, Math.Abs(v).ToString("N1", Inv), "−");

    /// <summary>Breakdown lines and "Last month": signed, one decimal, thousands separators; "±0" when it rounds to nothing.</summary>
    public static string ExactNet(double v) => ResourceView.IsZero(v) ? "±0" : (v < 0 ? "−" : "+") + Math.Abs(v).ToString("N1", Inv);

    /// <summary>Breakdown totals: signed whole number with thousands separators; "±0" when it rounds to nothing.</summary>
    public static string NetWhole(double v) => ResourceView.IsZero(v) ? "±0" : (v < 0 ? "−" : "+") + Math.Abs(v).ToString("N0", Inv);

    static string Signed(double v, string text, string minus) => v < 0 && text.Any(ch => ch is >= '1' and <= '9') ? minus + text : text;

    /// <summary>K/M/B with one decimal; the unit is promoted when the rounded figure would show 1000.0.</summary>
    static string Suffixed(double a)
    {
        var k = Math.Round(a / 1e3, 1, MidpointRounding.AwayFromZero);
        if (k < 1000) return k.ToString("0.0", Inv) + "K";
        var m = Math.Round(a / 1e6, 1, MidpointRounding.AwayFromZero);
        if (m < 1000) return m.ToString("0.0", Inv) + "M";
        return (a / 1e9).ToString("0.0", Inv) + "B";
    }
}
