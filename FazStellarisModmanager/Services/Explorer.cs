using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using FazStellarisModmanager.Core.IO;

namespace FazStellarisModmanager.Services;

public static class Explorer
{
    /// <summary>Shows a folder, or a file selected in its folder, in Windows Explorer. Returns what went wrong, or null.</summary>
    public static string? Open(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "There is no folder to open.";
        if (ExplorerArguments.For(path) is not { } arguments) return $"There is nothing at {path} any more.";
        try
        {
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })?.Dispose();
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return $"Explorer could not be opened: {ex.Message}";
        }
    }
}
