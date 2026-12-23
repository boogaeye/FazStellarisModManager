namespace FazStellarisModmanager.Core.Native;

/// <summary>
/// What a mod's native folder holds. <see cref="Manifest"/> is null when mod.json cannot be used and <see cref="Sha256"/> when the code file
/// (dll or C# assembly) is missing or unreadable; <see cref="Error"/> then says why in one line. <see cref="HasContent"/>: the mod has folders besides native,
/// so it also changes the game through script or assets.
/// </summary>
public sealed record NativeInfo(NativeManifest? Manifest, string? Error, string? DllPath, string? Sha256, bool HasContent)
{
    /// <summary>The code can be hashed and loaded: mod.json is good and the code file is there.</summary>
    public bool IsUsable => Manifest is not null && Sha256 is not null;

    /// <summary>Null when the content folder has no native\mod.json (also for archive mods: code is never loaded from a zip).</summary>
    public static NativeInfo? Read(string contentPath)
    {
        try
        {
            if (!NativeManifest.Exists(contentPath)) return null;
            var content = Directory.EnumerateDirectories(contentPath)
                .Any(d => !string.Equals(Path.GetFileName(d), NativeManifest.Folder, StringComparison.OrdinalIgnoreCase));
            NativeManifest manifest;
            try { manifest = NativeManifest.Parse(File.ReadAllText(NativeManifest.FileIn(contentPath))); }
            catch (InvalidDataException e) { return new NativeInfo(null, e.Message, null, null, content); }

            var code = Path.Combine(contentPath, NativeManifest.Folder, manifest.CodeFile);
            if (!File.Exists(code)) return new NativeInfo(manifest, $"native\\{manifest.CodeFile} is missing", code, null, content);
            return new NativeInfo(manifest, null, code, NativeApprovals.Sha256Of(code), content);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new NativeInfo(null, "the native folder could not be read: " + e.Message, null, null, false);
        }
    }
}
