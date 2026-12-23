using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FazStellarisModmanager.Core.IO;

namespace FazStellarisModmanager.Core.Native;

/// <summary>
/// &lt;game folder&gt;\snl.cfg, where <c>approve_all = 1</c> makes the Stellaris Native Loader run mods without an approval. The manager adds
/// a marked line of its own and removes only that one; the rest of the file, and an approve_all the user wrote, are never touched.
/// </summary>
public static partial class LoaderConfig
{
    public const string FileName = "snl.cfg";

    const string Mark = "; added by Faz Stellaris Mod Manager (developer mode)";

    /// <summary>The loader ignores what follows the number.</summary>
    public const string Line = "approve_all = 1 " + Mark;

    // Each byte is one character, so whatever the file holds is written back as it was. (File.ReadAllText would drop a BOM.)
    static readonly Encoding Bytes = Encoding.Latin1;

    static string Read(string file) => Bytes.GetString(File.ReadAllBytes(file));

    /// <summary>What the loader makes of the file: the first "approve_all = number" line counts.</summary>
    public static bool ApprovesAll(string text) =>
        text.Split((char)10).Select(l => Setting().Match(l)).FirstOrDefault(m => m.Success) is { } first
        && double.Parse(first.Groups[1].Value, CultureInfo.InvariantCulture) != 0;

    /// <summary>Puts <see cref="Line"/> at the top, before any approve_all that says otherwise. Does nothing when the check is already off.</summary>
    public static void TurnCheckOff(string gameDir)
    {
        var file = Path.Combine(gameDir, FileName);
        var text = File.Exists(file) ? Read(file) : "";
        if (!ApprovesAll(text)) AtomicFile.WriteAllBytes(file, Bytes.GetBytes(Line + "\r\n" + text));
    }

    /// <summary>Removes the manager's line, and the file when nothing else is in it.</summary>
    public static void Restore(string gameDir)
    {
        var file = Path.Combine(gameDir, FileName);
        if (!File.Exists(file)) return;
        var text = Read(file);
        var rest = string.Concat(Lines().Matches(text).Select(m => m.Value).Where(l => !l.Contains(Mark)));
        if (rest.Length == text.Length) return;
        if (rest.Length == 0) File.Delete(file);
        else AtomicFile.WriteAllBytes(file, Bytes.GetBytes(rest));
    }

    [GeneratedRegex(@"^[ \t\r\v\f]*approve_all[ \t\r\v\f]*=[ \t\r\v\f]*([+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?)")]
    private static partial Regex Setting();

    // Every line with its line end.
    [GeneratedRegex(@"[^\n]*\n|[^\n]+$")]
    private static partial Regex Lines();
}
