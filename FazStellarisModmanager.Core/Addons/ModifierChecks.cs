using System.Text.RegularExpressions;

namespace FazStellarisModmanager.Core.Addons;

/// <summary>
/// What the Technologies and Vassal Terms validators check of a modifier and its value, so both word it the same way: errors depend only on
/// the key and the value, warnings on this PC's modifier list (see <see cref="TechAddonCatalog.Modifiers"/>).
/// </summary>
internal static class ModifierChecks
{
    // Every modifier the game lists is a plain word of letters, digits and _.
    static readonly Regex KeyPattern = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);

    public static bool IsValidKey(string key) => KeyPattern.IsMatch(key);

    /// <summary>The error of a modifier key and value, or null when it is fine; <paramref name="noModifier"/> is the message for an empty key.</summary>
    public static string? Error(string key, double value, string noModifier)
    {
        if (!IsValidKey(key)) return key.Length == 0 ? noModifier : $"'{key}' isn't a valid modifier key.";
        return double.IsFinite(value) ? null : $"The value of {key} isn't a number.";
    }

    /// <summary>The warnings of a modifier with a valid key: not in this PC's modifier list, may not apply to an empire, and a value of 0.</summary>
    public static IEnumerable<string> Warnings(string key, double value, TechAddonCatalog catalog)
    {
        var info = catalog.FindModifier(key);
        if (info is null)
            yield return catalog.ModifiersFromLog
                ? $"{key} was not found in this PC's modifier list (modifiers.log)."
                : $"{key} couldn't be checked: this PC has no modifier list (modifiers.log).";
        else if (catalog.ModifiersFromLog && !TechValidator.AppliesToEmpire(info.Category))
            yield return $"{key} ({info.Category}) may not apply to an empire.";
        if (Math.Round(value, 4) == 0) yield return $"{key} is 0, so it changes nothing.";
    }
}
