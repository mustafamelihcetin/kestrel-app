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
        // A fresh name every time: a file left by an earlier failed export can never pass for this backup.
        var file = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}-{safe}.reg");
        bool ok = Run($"export \"{Full(keyPath)}\" \"{file}\" /y") && IsValid(file, keyPath);
        if (!ok)
        {
            try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw new IOException(Loc.T("Could not back up the key; nothing was changed.", "Yedek alınamadı; hiçbir şey değiştirilmedi."));
        }
        return file;
    }

    /// <summary>A real reg.exe export of that key: the header, then the key itself.</summary>
    public static bool IsValid(string file, string keyPath)
    {
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length < 40) return false;
            using var r = new StreamReader(file, detectEncodingFromByteOrderMarks: true);
            if (r.ReadLine()?.Trim() != "Windows Registry Editor Version 5.00") return false;
            var want = "[" + Full(keyPath).TrimEnd('\\') + "]";
            for (string? line; (line = r.ReadLine()) is not null;)
                if (line.Trim().Equals(want, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Every [key] line in the file is <paramref name="keyPath"/> itself or below it (deletions "[-…]" too).</summary>
    public static bool OnlyUnder(string file, string keyPath)
    {
        try
        {
            var root = Full(keyPath).TrimEnd('\\');
            using var r = new StreamReader(file, detectEncodingFromByteOrderMarks: true);
            bool any = false;
            for (string? line; (line = r.ReadLine()) is not null;)
            {
                var t = line.Trim();
                if (!t.StartsWith('[') || !t.EndsWith(']')) continue;
                var k = t[1..^1].TrimStart('-');
                if (!k.Equals(root, StringComparison.OrdinalIgnoreCase) && !k.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return false;
                any = true;
            }
            return any;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static void DeleteKey(string keyPath)
    {
        var (root, sub) = RegistryUtil.Split(keyPath);
        root.DeleteSubKeyTree(sub, throwOnMissingSubKey: false);
    }

    static string Full(string p) => p.StartsWith("HKCU\\") ? "HKEY_CURRENT_USER\\" + p[5..] : p.StartsWith("HKLM\\") ? "HKEY_LOCAL_MACHINE\\" + p[5..] : p;

    static bool Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("reg.exe", args) { CreateNoWindow = true, UseShellExecute = false })!;
        if (!p.WaitForExit(30_000)) { try { p.Kill(); } catch (InvalidOperationException) { } return false; }
        return p.ExitCode == 0;
    }

    /// <summary>SHA-256 of a backup, kept in the journal so undo can tell whether the file changed since.</summary>
    public static string Hash(string file)
    {
        using var fs = File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs));
    }

    /// <summary>Data for a reg-import journal record: the backup, its key and its hash.</summary>
    public static Dictionary<string, string?> RecordData(string file, string key) =>
        new() { ["file"] = file, ["key"] = key, ["sha256"] = Hash(file) };
}
