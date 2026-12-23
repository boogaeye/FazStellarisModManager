namespace FazStellarisModmanager.Core.Snapshots;

/// <summary>
/// Files in a mod that never reach the game and must not make two copies of it differ: everything inside a folder whose name starts
/// with "." (.git, .vs, .idea, ...), plus the .git, .gitignore and .gitattributes files that come with a repository. Other files that start with
/// "." do count: a Workshop mod ships real scripts named "...MECR_x.txt".
/// </summary>
public static class IgnoredPaths
{
    static readonly HashSet<string> GitFiles = new([".git", ".gitignore", ".gitattributes"], StringComparer.OrdinalIgnoreCase);

    /// <param name="relativePath">The file's path inside the mod's folder, with either slash.</param>
    public static bool IsIgnored(string relativePath)
    {
        var parts = relativePath.Split('/', '\\');
        return parts[..^1].Any(p => p.StartsWith('.')) || GitFiles.Contains(parts[^1]);
    }
}
