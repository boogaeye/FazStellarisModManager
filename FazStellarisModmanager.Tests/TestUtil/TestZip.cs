using System.IO.Compression;

namespace FazStellarisModmanager.Tests.TestUtil;

public static class TestZip
{
    /// <summary>Writes a zip whose entries have exactly these names. Returns its path.</summary>
    public static string Create(string path, params (string Name, string Text)[] entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (name, text) in entries)
        {
            using var w = new StreamWriter(zip.CreateEntry(name).Open());
            w.Write(text);
        }
        return path;
    }
}
