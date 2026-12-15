using Kestrel.Core.Startup;

namespace Kestrel.Core.Apps;

/// <summary>A registry entry that provably points at nothing. Kestrel deletes nothing it cannot prove.</summary>
public sealed record RegistryFinding(string Rule, string Key, string? Value, string Title, string Evidence, bool NeedsAdmin);

/// <summary>Conservative registry care. Microsoft does not support registry cleaners (KB2563254) and
/// they bring no measurable speed-up; these rules only remove entries whose target file is gone, which
/// is clutter in Settings, Open With and Run dialogs. Every fix is backed up as a .reg file.</summary>
public static class RegistryCare
{
    public static List<RegistryFinding> Scan(Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var list = new List<RegistryFinding>();
        Try(() => OrphanUninstallEntries(list, exists));
        Try(() => AppPaths(list, exists));
        Try(() => OpenWith(list, exists));
        Try(() => SharedDlls(list, exists));
        return list;
    }

    /// <summary>Windows' own folders and WindowsApps are access-controlled: "not found" there may
    /// only mean "not allowed to look". Kestrel never judges entries that point inside them.</summary>
    internal static bool Untouchable(string path)
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return path.StartsWith(win, StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\WindowsApps", StringComparison.OrdinalIgnoreCase)
            || path.Contains(@"\SystemApps", StringComparison.OrdinalIgnoreCase);
    }

    static void Try(Action a)
    {
        try { a(); } catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// <summary>Settings › Apps lists it, but its uninstaller and its folder are both gone.</summary>
    static void OrphanUninstallEntries(List<RegistryFinding> list, Func<string, bool> exists)
    {
        foreach (var root in new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall",
                                     @"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall",
                                     @"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using var k = RegistryUtil.Open(root);
            if (k is null) continue;
            foreach (var sub in k.GetSubKeyNames())
            {
                using var a = k.OpenSubKey(sub);
                var name = a?.GetValue("DisplayName")?.ToString();
                var un = a?.GetValue("UninstallString")?.ToString();
                if (a is null || string.IsNullOrEmpty(name) || string.IsNullOrEmpty(un)) continue;
                if (un.Contains("msiexec", StringComparison.OrdinalIgnoreCase)) continue; // MSI knows its own state
                var exe = CommandLine.ExtractPath(un, exists);
                var loc = a.GetValue("InstallLocation")?.ToString()?.Trim().Trim('"');
                if (exe is null || exists(exe) || Untouchable(exe)) continue;
                if (!string.IsNullOrEmpty(loc) && Directory.Exists(loc)) continue;
                list.Add(new("uninstall", root + "\\" + sub, null,
                    Loc.T($"“{name}” is listed as installed, but it is gone", $"“{name}” kurulu görünüyor ama silinmiş"),
                    Loc.T($"Uninstaller not found: {exe}", $"Kaldırıcı bulunamadı: {exe}"), root.StartsWith("HKLM")));
            }
        }
    }

    /// <summary>App Paths let "Run" start a program by name; these point to deleted programs.</summary>
    static void AppPaths(List<RegistryFinding> list, Func<string, bool> exists)
    {
        foreach (var root in new[] { @"HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths", @"HKLM\Software\Microsoft\Windows\CurrentVersion\App Paths" })
        {
            using var k = RegistryUtil.Open(root);
            if (k is null) continue;
            foreach (var sub in k.GetSubKeyNames())
            {
                using var a = k.OpenSubKey(sub);
                var v = a?.GetValue("")?.ToString();
                if (string.IsNullOrWhiteSpace(v)) continue;
                var p = CommandLine.ExtractPath(v, exists);
                if (p is null || exists(p) || !Path.IsPathRooted(p) || Untouchable(p)) continue;
                list.Add(new("apppaths", root + "\\" + sub, null,
                    Loc.T($"Run shortcut “{sub}” points to a deleted program", $"“{sub}” çalıştır kısayolu silinmiş bir programı gösteriyor"),
                    p, root.StartsWith("HKLM")));
            }
        }
    }

    /// <summary>"Open with" entries for programs that no longer exist.</summary>
    static void OpenWith(List<RegistryFinding> list, Func<string, bool> exists)
    {
        const string root = @"HKCU\Software\Classes\Applications";
        using var k = RegistryUtil.Open(root);
        if (k is null) return;
        foreach (var sub in k.GetSubKeyNames())
        {
            using var c = k.OpenSubKey(sub + @"\shell\open\command");
            var v = c?.GetValue("")?.ToString();
            if (string.IsNullOrWhiteSpace(v)) continue;
            var p = CommandLine.ExtractPath(v, exists);
            if (p is null || exists(p) || !Path.IsPathRooted(p) || Untouchable(p)) continue;
            list.Add(new("openwith", root + "\\" + sub, null,
                Loc.T($"“Open with {sub}” points to a deleted program", $"“{sub} ile aç” silinmiş bir programı gösteriyor"), p, false));
        }
    }

    /// <summary>Shared DLL reference counts for files that are gone.</summary>
    static void SharedDlls(List<RegistryFinding> list, Func<string, bool> exists)
    {
        const string root = @"HKLM\Software\Microsoft\Windows\CurrentVersion\SharedDLLs";
        using var k = RegistryUtil.Open(root);
        if (k is null) return;
        foreach (var name in k.GetValueNames())
        {
            if (name.Length < 4 || !Path.IsPathRooted(name)) continue;
            var p = Environment.ExpandEnvironmentVariables(name);
            if (exists(p) || Directory.Exists(p) || Untouchable(p)) continue;
            list.Add(new("shareddll", root, name, Loc.T("Shared file record for a deleted file", "Silinmiş bir dosya için paylaşılan dosya kaydı"), p, true));
        }
    }

    /// <summary>Backs up, then removes. One .reg file per key (values back up their whole key).</summary>
    public static (int fixedCount, List<string> failed) Fix(IEnumerable<RegistryFinding> items, History.Journal j)
    {
        var failed = new List<string>();
        int done = 0;
        var group = Guid.NewGuid().ToString("N");
        foreach (var byKey in items.GroupBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var file = RegistryBackup.Export(byKey.Key);
                // Journaled before anything is removed: if History can't be written, nothing changes.
                var rec = j.Add(new History.ChangeRecord
                {
                    Title = byKey.Count() == 1 ? Loc.T($"Registry: removed {byKey.First().Title}", $"Kayıt defteri: kaldırıldı — {byKey.First().Title}")
                                               : Loc.T($"Registry: removed {byKey.Count()} entries under {byKey.Key}", $"Kayıt defterinden {byKey.Count()} boşa duran kayıt kaldırıldı"),
                    Kind = "reg-import", Group = group, Data = RegistryBackup.RecordData(file, byKey.Key),
                });
                int before = done;
                try
                {
                    foreach (var f in byKey)
                    {
                        if (f.Value is null) RegistryBackup.DeleteKey(f.Key);
                        else
                        {
                            using var k = RegistryUtil.Open(f.Key, write: true);
                            k?.DeleteValue(f.Value, false);
                        }
                        done++;
                    }
                }
                catch { if (done == before) j.Remove(rec); throw; } // nothing removed: no History line
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                failed.Add(byKey.Key + Loc.T(" (needs admin)", " (yönetici gerekli)"));
            }
            catch (Exception ex) { failed.Add($"{byKey.Key}: {ex.Message}"); }
        }
        return (done, failed);
    }
}
