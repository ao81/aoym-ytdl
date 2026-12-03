using System.Runtime.InteropServices;

namespace AoymYtdl;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetDefaultFont(new Font("MS UI Gothic", 9));
        Application.Run(new MainForm());
    }

    internal static string GetDownloadsFolder()
    {
        var downloadsId = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        SHGetKnownFolderPath(in downloadsId, 0, nint.Zero, out var path);
        try
        {
            return Marshal.PtrToStringUni(path)
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
