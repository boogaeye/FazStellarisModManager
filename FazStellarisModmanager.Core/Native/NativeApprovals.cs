using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using FazStellarisModmanager.Core.IO;

namespace FazStellarisModmanager.Core.Native;

/// <summary>One dll the user agreed to run: the mod's descriptor ("mod/x.mod"), the dll's file name and its SHA-256 (lowercase hex).</summary>
public sealed record NativeApproval(
    [property: JsonPropertyName("descriptor")] string Descriptor,
    [property: JsonPropertyName("dll")] string Dll,
    [property: JsonPropertyName("sha256")] string Sha256);

/// <summary>
/// &lt;user dir&gt;\snl\approved.json, which the Stellaris Native Loader reads before it loads a mod's dll. The manager is the only writer.
/// </summary>
public static class NativeApprovals
{
    public const string FileRel = "snl/approved.json";

    static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    sealed record FileShape([property: JsonPropertyName("approved")] List<NativeApproval> Approved);

    public static string FileIn(string userDir) => Path.Combine(userDir, "snl", "approved.json");

    /// <summary>The approvals on disk. A missing, unreadable or corrupt file approves nothing; entries that are not well formed are skipped.</summary>
    public static List<NativeApproval> Load(string userDir)
    {
        try { return Read(userDir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    // Like Load, but a file that exists and cannot be opened is an error: Approve must not write a new file without its entries.
    static List<NativeApproval> Read(string userDir)
    {
        var result = new List<NativeApproval>();
        try
        {
            var file = FileIn(userDir);
            if (!File.Exists(file)) return result;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("approved", out var list) || list.ValueKind != JsonValueKind.Array) return result;
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var (descriptor, dll, sha) = (Text(item, "descriptor"), Text(item, "dll"), Text(item, "sha256"));
                if (descriptor is null || dll is null || sha is null || !IsSha256(sha)) continue;
                result.Add(new NativeApproval(descriptor, dll, sha));
            }
        }
        catch (JsonException) { result.Clear(); }
        return result;
    }

    /// <summary>True when that exact dll of that mod is approved. Descriptor and dll compare without case and with either slash.</summary>
    public static bool Allows(IEnumerable<NativeApproval> approvals, string descriptorRel, string dll, string sha256) =>
        IsSha256(sha256) && approvals.Any(a => a.Sha256 == sha256 && Same(a.Descriptor, descriptorRel) && Same(a.Dll, dll));

    /// <summary>
    /// Adds approvals, replacing every older entry of the same descriptor (a mod has one dll, so its old hash is no longer wanted).
    /// Throws when the existing file cannot be read (it is in use, say) instead of writing a new one without its entries.
    /// </summary>
    public static void Approve(string userDir, IReadOnlyCollection<NativeApproval> add)
    {
        if (add.Count == 0) return;
        var kept = Read(userDir).Where(old => !add.Any(a => Same(a.Descriptor, old.Descriptor))).ToList();
        kept.AddRange(add.Select(a => a with { Descriptor = a.Descriptor.Replace((char)92, '/') }));
        var file = FileIn(userDir);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        AtomicFile.WriteAllText(file, JsonSerializer.Serialize(new FileShape(kept), Json));
    }

    /// <summary>SHA-256 of a file as lowercase hex, the way the loader writes it.</summary>
    public static string Sha256Of(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    static bool Same(string a, string b) => Folded(a) == Folded(b);

    /// <summary>The loader's form for comparing names: '/' for every '\', and A to Z in lower case (other letters keep their case).</summary>
    public static string Folded(string text) =>
        string.Create(text.Length, text, static (span, source) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                var c = source[i];
                span[i] = c == (char)92 ? '/' : c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
            }
        });

    static bool IsSha256(string s) => s.Length == 64 && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    static string? Text(JsonElement item, string key) =>
        item.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
