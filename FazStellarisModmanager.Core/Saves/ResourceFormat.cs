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
        var text = a < 10_000 ? a.ToString("N0", Inv) : Suffixed(a);
        return Signed(v, text, "−");
    }

    /// <summary>Signed monthly net: "±0" when it rounds to nothing, one decimal below 100, whole numbers below 10,000.</summary>
    public static string Net(double v)
    {
        if (ResourceView.IsZero(v)) return "±0";
        var a = Math.Abs(v);
        var text = a < 100 ? a.ToString("0.#", Inv) : a < 10_000 ? a.ToString("N0", Inv) : Suffixed(a);
        return (v < 0 ? "−" : "+") + text;
    }

    /// <summary>Hover text: the exact amount with one decimal.</summary>
    public static string Exact(double v) => Signed(v, Math.Abs(v).ToString("N1", Inv), "−");

    static string Signed(double v, string text, string minus) => v < 0 && text.Any(ch => ch is >= '1' and <= '9') ? minus + text : text;

    static string Suffixed(double a) =>
        a >= 1e9 ? (a / 1e9).ToString("0.0", Inv) + "B"
        : a >= 1e6 ? (a / 1e6).ToString("0.0", Inv) + "M"
        : (a / 1e3).ToString("0.0", Inv) + "K";
}
