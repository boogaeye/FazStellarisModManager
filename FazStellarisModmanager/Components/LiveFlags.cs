using FazStellarisModmanager.Core.Saves;

namespace FazStellarisModmanager.Components;

/// <summary>An empire's flag as the Live Game tab draws it: a square in the flag's first colour with the name's initial.</summary>
public static class LiveFlags
{
    static readonly Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["red"] = "#b3261e", ["dark_red"] = "#7a1a14", ["burgundy"] = "#6d1b33", ["orange"] = "#d9761e", ["yellow"] = "#d6b31f",
        ["light_green"] = "#6fbf4a", ["green"] = "#2e7d32", ["dark_green"] = "#1e4d22", ["turquoise"] = "#1fa7a0", ["teal"] = "#18736e",
        ["light_blue"] = "#4aa3df", ["blue"] = "#2b5f9e", ["dark_blue"] = "#1a3566", ["indigo"] = "#3f3a8f", ["purple"] = "#6a3d9a",
        ["pink"] = "#d0679d", ["light_grey"] = "#a6adb5", ["grey"] = "#6b737c", ["dark_grey"] = "#3c4249", ["black"] = "#1b1d21",
        ["white"] = "#e8ebee", ["brown"] = "#7a5230", ["dark_brown"] = "#4d321c", ["beige"] = "#c8b28a",
    };

    public static string Color(CountryFlag? flag)
    {
        var name = flag?.Colors.FirstOrDefault(c => !string.Equals(c, "null", StringComparison.OrdinalIgnoreCase));
        return name is not null && Colors.TryGetValue(name, out var hex) ? hex : "#3a4a5c";
    }

    public static string Initial(string name) => name.Length > 0 && name != "???" ? char.ToUpperInvariant(name[0]).ToString() : "?";
}
