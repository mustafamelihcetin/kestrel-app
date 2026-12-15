using System.Diagnostics;

namespace Kestrel.Core.Apps;

/// <summary>Exports keys with reg.exe before Kestrel deletes anything, so "Undo" can import them back.</summary>
public static class RegistryBackup
{
    public static string Export(string keyPath)
    {
        var dir = AppData.SecureRoot is { } sec ? Directory.CreateDirectory(Path.Combine(sec, "backups")).FullName : AppData.Dir("backups");
        var safe = new string(keyPath.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
        if (safe.Length > 80) safe = safe[^80..];
        var file = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{safe}.reg");
        Run($"export \"{Full(keyPath)}\" \"{file}\" /y");
        if (!File.Exists(file)) throw new IOException(Loc.T("Could not back up the key; nothing was changed.", "Yedek alınamadı; hiçbir şey değiştirilmedi."));
        return file;
    }

    public static void DeleteKey(string keyPath)
    {
        var (root, sub) = RegistryUtil.Split(keyPath);
        root.DeleteSubKeyTree(sub, throwOnMissingSubKey: false);
    }

    static string Full(string p) => p.StartsWith("HKCU\\") ? "HKEY_CURRENT_USER\\" + p[5..] : p.StartsWith("HKLM\\") ? "HKEY_LOCAL_MACHINE\\" + p[5..] : p;

    static void Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("reg.exe", args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true })!;
        p.WaitForExit(30_000);
    }
}
