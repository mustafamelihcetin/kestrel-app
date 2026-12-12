namespace Kestrel.Core;

/// <summary>Writes unexpected errors to %LocalAppData%\Kestrel\errors.log (kept under 256 KB),
/// so a crash leaves something to look at instead of nothing.</summary>
public static class ErrorLog
{
    public static string Path => AppData.File("errors.log");

    public static void Write(Exception ex, string where)
    {
        try
        {
            var p = Path;
            if (File.Exists(p) && new FileInfo(p).Length > 256 * 1024) File.Move(p, p + ".old", overwrite: true);
            File.AppendAllText(p, $"[{DateTime.Now:O}] {where}: {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* logging must never throw */ }
    }
}
