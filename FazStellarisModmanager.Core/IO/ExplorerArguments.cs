namespace FazStellarisModmanager.Core.IO;

/// <summary>The command line that makes Windows Explorer show a path.</summary>
public static class ExplorerArguments
{
    /// <summary>Opens a folder, or the folder of a file with the file selected (it is never run). Null when there is nothing at the path.</summary>
    public static string? For(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            // Explorer only understands backslashes; descriptors are written with the other kind.
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            return Directory.Exists(full) ? $"\"{full}\"" : File.Exists(full) ? $"/select,\"{full}\"" : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException) { return null; }
    }
}
