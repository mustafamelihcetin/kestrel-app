using System.Diagnostics;
using Kestrel.Core.History;
using Kestrel.Core.Startup;
using Microsoft.Win32;

namespace Kestrel.Core.ContextMenu;

public enum MenuPlace { Files, Folders, Background, Drives }

/// <summary>
/// One entry a program added to the right-click menu. Two kinds, each switched off the way Windows itself supports:
/// a simple command (shell verb) gets the LegacyDisable value; a shell extension (COM handler) goes on Windows'
/// "Shell Extensions\Blocked" list. Both are one registry value, journaled, so they switch back exactly.
/// </summary>
public sealed class MenuEntry
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required bool IsHandler { get; init; }
    public required string Program { get; init; }       // exe or dll that does the work
    public string Publisher { get; init; } = "";
    public List<MenuPlace> Places { get; } = [];
    /// <summary>Registry keys of a verb (one per place), or the handler's CLSID.</summary>
    public List<string> Keys { get; } = [];
    public bool Enabled { get; set; }
    public bool NeedsAdmin { get; init; }
}

public static class ContextMenus
{
    internal const string Blocked = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

    static readonly (string Cls, MenuPlace Place)[] Classes =
    [
        ("*", MenuPlace.Files), ("AllFilesystemObjects", MenuPlace.Files), ("Directory", MenuPlace.Folders), ("Folder", MenuPlace.Folders),
        (@"Directory\Background", MenuPlace.Background), ("DesktopBackground", MenuPlace.Background), ("Drive", MenuPlace.Drives),
    ];

    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";

    /// <summary>Programs' own entries; Windows' built-in ones are left out.</summary>
    public static List<MenuEntry> Scan()
    {
        var byId = new Dictionary<string, MenuEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var (cls, place) in Classes)
        {
            try { Verbs(cls, place, byId); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { ErrorLog.Write(ex, "ContextMenu:" + cls); }
            try { Handlers(cls, place, byId); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { ErrorLog.Write(ex, "ContextMenu:" + cls); }
        }
        return byId.Values.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    static void Verbs(string cls, MenuPlace place, Dictionary<string, MenuEntry> byId)
    {
        using var shell = Registry.ClassesRoot.OpenSubKey(cls + @"\shell");
        if (shell is null) return;
        foreach (var verb in shell.GetSubKeyNames())
        {
            using var v = shell.OpenSubKey(verb);
            if (v is null || v.GetValue("ProgrammaticAccessOnly") is not null) continue;
            using var cmd = v.OpenSubKey("command");
            var exe = CommandLine.ExtractPath(cmd?.GetValue(null) as string);
            if (exe is null || IsWindows(exe)) continue;
            var name = Clean(Indirect(v.GetValue("MUIVerb") as string) ?? v.GetValue(null) as string ?? verb);
            var userKey = $@"HKCU\Software\Classes\{cls}\shell\{verb}";
            var key = RegistryUtil.KeyExists(userKey) ? userKey : $@"HKLM\SOFTWARE\Classes\{cls}\shell\{verb}";
            var id = "verb:" + verb + "|" + exe;
            if (!byId.TryGetValue(id, out var e))
                byId[id] = e = new MenuEntry
                {
                    Id = id, Name = name, IsHandler = false, Program = exe, Publisher = Company(exe),
                    Enabled = v.GetValue("LegacyDisable") is null, NeedsAdmin = key.StartsWith("HKLM"),
                };
            if (!e.Places.Contains(place)) e.Places.Add(place);
            e.Keys.Add(key);
        }
    }

    static void Handlers(string cls, MenuPlace place, Dictionary<string, MenuEntry> byId)
    {
        using var hs = Registry.ClassesRoot.OpenSubKey(cls + @"\shellex\ContextMenuHandlers");
        if (hs is null) return;
        foreach (var h in hs.GetSubKeyNames())
        {
            using var hk = hs.OpenSubKey(h);
            var clsid = (hk?.GetValue(null) as string) is { Length: > 0 } c && c.StartsWith('{') ? c : h;
            if (!clsid.StartsWith('{')) continue;
            using var ck = Registry.ClassesRoot.OpenSubKey($@"CLSID\{clsid}");
            using var srv = ck?.OpenSubKey("InprocServer32");
            var dll = srv?.GetValue(null) as string;
            if (string.IsNullOrWhiteSpace(dll)) continue;
            dll = Environment.ExpandEnvironmentVariables(dll.Trim('"'));
            if (IsWindows(dll)) continue;
            var id = "clsid:" + clsid;
            if (!byId.TryGetValue(id, out var e))
            {
                var name = Friendly(ck?.GetValue(null) as string is { Length: > 0 } n ? n : h.StartsWith('{') ? Path.GetFileNameWithoutExtension(dll) : h, dll);
                byId[id] = e = new MenuEntry
                {
                    Id = id, Name = name, IsHandler = true, Program = dll, Publisher = Company(dll),
                    Enabled = !IsBlocked(clsid), NeedsAdmin = true,
                };
                e.Keys.Add(clsid);
            }
            if (!e.Places.Contains(place)) e.Places.Add(place);
        }
    }

    /// <summary>"DesktopContext Class" in nvshext.dll → "NVIDIA Control Panel: DesktopContext". Handler names are
    /// developers' class names; the product they belong to is what a person recognises.</summary>
    internal static string Friendly(string raw, string dll)
    {
        var n = System.Text.RegularExpressions.Regex.Replace(Clean(raw), @"\s*(Class|Shell\s*Extension(\s*Win\d+)?|ShellExt|Context\s*Menu(\s*Handler)?)\s*$", "",
                                                             System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
        if (n.Length == 0) n = Clean(raw);
        string product = "";
        try { if (File.Exists(dll)) product = FileVersionInfo.GetVersionInfo(dll).ProductName?.Trim() ?? ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (product.Length == 0 || n.Contains(product, StringComparison.OrdinalIgnoreCase)) return n;
        if (product.Contains(n, StringComparison.OrdinalIgnoreCase)) return product;
        return $"{product}: {n}";
    }

    static bool IsBlocked(string clsid)
    {
        using var k = RegistryUtil.Open(Blocked);
        return k?.GetValue(clsid) is not null;
    }

    // Windows' own: the Windows folder, and Defender, which lives outside it (ProgramData / Program Files).
    static bool IsWindows(string path) =>
        (path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase) && !path.Contains(@"\Installer\", StringComparison.OrdinalIgnoreCase))
        || path.Contains(@"\Windows Defender\", StringComparison.OrdinalIgnoreCase);

    static string Company(string path)
    {
        try { return File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).CompanyName?.Trim() ?? "" : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    static string? Indirect(string? s) => s is not null && s.StartsWith('@') ? Startup.Indirect.Load(s) : s;

    static string Clean(string s) => s.Replace("&", "").Trim();

    /// <summary>Switches an entry off or on. Journaled as one group, so History can put it back.</summary>
    public static void Set(MenuEntry e, bool on, Journal j)
    {
        var group = Guid.NewGuid().ToString("N");
        var title = on ? Loc.T($"Right-click: shown {e.Name}", $"Sağ tık: gösterildi {e.Name}") : Loc.T($"Right-click: hidden {e.Name}", $"Sağ tık: gizlendi {e.Name}");
        var targets = e.IsHandler ? [(Blocked, e.Keys[0])] : e.Keys.Select(k => (k, "LegacyDisable")).ToList();
        // Check write access first, so a refusal leaves nothing half-done.
        foreach (var (key, _) in targets) using (RegistryUtil.Open(key, write: true)) { }
        foreach (var (key, name) in targets)
        {
            var d = RegistryUtil.Capture(key, name);
            d["target"] = "menu:" + e.Id;
            j.Add(new ChangeRecord { Title = title, Kind = "regvalue", Group = group, Data = d });
            using var k = RegistryUtil.Open(key, write: true)!;
            if (on) k.DeleteValue(name, throwOnMissingValue: false);
            else k.SetValue(name, "", RegistryValueKind.String);
        }
        e.Enabled = on;
    }
}
