using System.Text.Json;
using System.Text.RegularExpressions;

namespace FazStellarisModmanager.Core.Native;

/// <summary>
/// native\mod.json of a mod that carries code for the Stellaris Native Loader: a native dll (<see cref="Dll"/>) or a C# assembly
/// (<see cref="Assembly"/>), exactly one of the two. <see cref="LoadAfter"/> and <see cref="LoadBefore"/> hold
/// mod names as descriptors spell them; they place the mod when it is added to a list.
/// </summary>
public sealed partial record NativeManifest(
    string Id,
    string Name,
    string? Dll,
    string? Assembly,
    string? Version,
    string? Author,
    string? Description,
    IReadOnlyList<string> LoadAfter,
    IReadOnlyList<string> LoadBefore)
{
    public const string Folder = "native";
    public const string FileName = "mod.json";

    /// <summary>The file in the native folder that holds the code: the dll, or the assembly of a C# mod.</summary>
    public string CodeFile => Dll ?? Assembly!;

    /// <summary>True when the code is a C# assembly rather than a native dll.</summary>
    public bool IsManaged => Assembly is not null;

    public static string FileIn(string contentPath) => Path.Combine(contentPath, Folder, FileName);

    /// <summary>True when the mod's content folder has native\mod.json.</summary>
    public static bool Exists(string contentPath) => contentPath.Length > 0 && File.Exists(FileIn(contentPath));

    /// <summary>
    /// Reads a mod.json by the loader's rules: id and name are required text, and so is exactly one of dll and assembly; id is lowercase
    /// a-z, 0-9 and _; dll and assembly are each a bare file name ending in .dll made of letters, digits, _ - and . only, so it cannot name anything outside the native folder.
    /// </summary>
    /// <exception cref="InvalidDataException">The text is not such a file; the message says why in one line.</exception>
    public static NativeManifest Parse(string json)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { throw new InvalidDataException("native\\mod.json is not valid JSON"); }
        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("native\\mod.json is not valid JSON");
            // The loader uses the first of a repeated key, JSON libraries the last: refuse, so both always mean the same file.
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
                if (!seen.Add(property.Name)) throw new InvalidDataException($"mod.json has \"{property.Name}\" more than once");
            var (hasDll, hasAssembly) = (root.TryGetProperty("dll", out _), root.TryGetProperty("assembly", out _));
            if (hasDll && hasAssembly) throw new InvalidDataException("mod.json must have \"dll\" or \"assembly\", not both");
            if (!hasDll && !hasAssembly) throw new InvalidDataException("mod.json has no \"dll\" or \"assembly\"");
            var m = new NativeManifest(
                Text(root, "id", required: true)!,
                Text(root, "name", required: true)!,
                hasDll ? Text(root, "dll", required: true) : null,
                hasAssembly ? Text(root, "assembly", required: true) : null,
                Text(root, "version", required: false),
                Text(root, "author", required: false),
                Text(root, "description", required: false),
                Names(root, "load_after"),
                Names(root, "load_before"));
            if (!IdPattern().IsMatch(m.Id)) throw new InvalidDataException("\"id\" in mod.json may only hold lowercase a-z, 0-9 and _");
            var key = m.IsManaged ? "assembly" : "dll";
            if (!DllPattern().IsMatch(m.CodeFile) || m.CodeFile.Length > 128)
                throw new InvalidDataException($"\"{key}\" in mod.json must be a file name ending in .dll, of letters, digits, _ - and . only");
            return m;
        }
    }

    static string? Text(JsonElement root, string key, bool required)
    {
        if (!root.TryGetProperty(key, out var value))
            return required ? throw new InvalidDataException($"mod.json has no \"{key}\"") : null;
        if (value.ValueKind != JsonValueKind.String || (required && value.GetString()!.Length == 0))
            throw new InvalidDataException($"\"{key}\" in mod.json must be {(required ? "non-empty text" : "text")}");
        return value.GetString();
    }

    static List<string> Names(JsonElement root, string key)
    {
        if (!root.TryGetProperty(key, out var value)) return [];
        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
            throw new InvalidDataException($"\"{key}\" in mod.json must be a list of mod names");
        return value.EnumerateArray().Select(e => e.GetString()!).ToList();
    }

    [GeneratedRegex(@"^[a-z0-9_]{1,64}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+\.[dD][lL][lL]\z")]
    private static partial Regex DllPattern();
}
