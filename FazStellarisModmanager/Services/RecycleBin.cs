using System;
using System.IO;
using System.Runtime.InteropServices;

namespace FazStellarisModmanager.Services;

public static class RecycleBin
{
    const uint Delete = 3;
    const ushort Silent = 0x4, NoConfirmation = 0x10, AllowUndo = 0x40, NoErrorUi = 0x400, WarnBeforeDeletingForGood = 0x4000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct FileOperation
    {
        public IntPtr Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public IntPtr NameMappings;
        public string? ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHFileOperation(ref FileOperation operation);

    /// <summary>
    /// Moves a file or folder to the Recycle Bin. When Windows can only delete it for good (it is too big for the bin), it asks the user first.
    /// </summary>
    /// <exception cref="IOException">It could not be moved, or the user said no.</exception>
    public static void Send(string path)
    {
        var operation = new FileOperation
        {
            Function = Delete,
            From = Path.GetFullPath(path) + (char)0, // a list of paths: each ends with a null, and the string adds the one that ends the list
            Flags = Silent | NoConfirmation | AllowUndo | NoErrorUi | WarnBeforeDeletingForGood,
        };
        var error = SHFileOperation(ref operation);
        if (error != 0) throw new IOException($"Windows error {error}");
        if (operation.Aborted) throw new IOException("it was cancelled");
    }
}
