using System.Management;
using Microsoft.Win32;

namespace Kestrel.Core.Startup;

/// <summary>
/// The less obvious places Autoruns also covers, chosen for what they mean to a person:
/// Office add-ins (why Outlook or Excel opens slowly), Run entries set by policy, Active Setup,
/// and WMI event subscriptions (a favourite hiding place for malware).
/// </summary>
public static class MoreSources
{
    static readonly string[] OfficeApps = ["Outlook", "Excel", "Word", "PowerPoint", "OneNote", "Access", "MS Project", "Visio"];

    public static IEnumerable<AutostartEntry> ScanOfficeAddins()
    {
        foreach (var (hive, root, machine) in new[]
        {
            ("HKCU", @"Software\Microsoft\Office", false),
            ("HKLM", @"Software\Microsoft\Office", true),
            ("HKLM", @"Software\WOW6432Node\Microsoft\Office", true),
        })
            foreach (var app in OfficeApps)
            {
                var keyPath = $@"{hive}\{root}\{app}\Addins";
                using var addins = RegistryUtil.Open(keyPath);
                if (addins is null) continue;
                foreach (var progId in addins.GetSubKeyNames())
                {
                    using var a = addins.OpenSubKey(progId);
                    if (a?.GetValue("LoadBehavior") is not int lb) continue;
                    // 3 = loads when the app starts; 2 = installed but not loaded (how Office and Kestrel turn one off).
                    if (lb != 3 && lb != 2) continue;
                    var name = a.GetValue("FriendlyName") as string is { Length: > 0 } f ? f : progId;
                    yield return new AutostartEntry
                    {
                        Id = $"office|{keyPath}\\{progId}",
                        Name = $"{name} ({app})",
                        Source = SourceKind.OfficeAddin,
                        Location = $@"{keyPath}\{progId}",
                        Command = progId,
                        ImagePath = AddinPath(progId, a.GetValue("Manifest") as string),
                        MachineWide = machine,
                        State = lb == 3 ? EntryState.Enabled : EntryState.Disabled,
                        CanToggle = true,
                        NeedsAdmin = machine,
                        Description = a.GetValue("Description") as string ?? "",
                        Data = { ["key"] = $@"{keyPath}\{progId}", ["app"] = app },
                    };
                }
            }
    }

    // A COM add-in's DLL (ProgId → CLSID → InprocServer32), or a VSTO add-in's manifest ("file:///…vsto|vstolocal").
    static string? AddinPath(string progId, string? manifest)
    {
        if (manifest is { Length: > 0 })
        {
            var m = manifest.Split('|')[0];
            if (m.StartsWith("file:///", StringComparison.OrdinalIgnoreCase)) m = Uri.UnescapeDataString(m[8..]).Replace('/', '\\');
            return m;
        }
        using var clsidKey = Registry.ClassesRoot.OpenSubKey(progId + @"\CLSID");
        if (clsidKey?.GetValue(null) is not string clsid) return null;
        using var srv = Registry.ClassesRoot.OpenSubKey($@"CLSID\{clsid}\InprocServer32");
        return srv?.GetValue(null) is string dll ? Environment.ExpandEnvironmentVariables(dll.Trim('"')) : null;
    }

    /// <summary>Run entries pushed by a policy (Group Policy or a program pretending to be one). Shown, not switched.</summary>
    public static IEnumerable<AutostartEntry> ScanPolicyRun()
    {
        foreach (var (path, machine) in new[]
        {
            (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run", false),
            (@"HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run", true),
        })
        {
            using var k = RegistryUtil.Open(path);
            if (k is null) continue;
            foreach (var name in k.GetValueNames().Where(n => n.Length > 0))
            {
                var cmd = k.GetValue(name)?.ToString() ?? "";
                yield return new AutostartEntry
                {
                    Id = $"policyrun|{path}|{name}", Name = name, Source = SourceKind.PolicyRun, Location = path, Command = cmd,
                    ImagePath = CommandLine.ExtractPath(cmd), MachineWide = machine, State = EntryState.Enabled, CanToggle = false, NeedsAdmin = machine,
                    Note = Loc.T("Set by a policy. Change it in Group Policy, or ask your IT department.", "Bir ilkeyle ayarlanmış. Grup İlkesi'nden değiştir ya da BT bölümüne sor."),
                };
            }
        }
    }

    /// <summary>Active Setup: runs once per user at sign-in. Mostly Windows' own; others are worth seeing.</summary>
    public static IEnumerable<AutostartEntry> ScanActiveSetup()
    {
        foreach (var root in new[] { @"HKLM\SOFTWARE\Microsoft\Active Setup\Installed Components", @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Active Setup\Installed Components" })
        {
            using var k = RegistryUtil.Open(root);
            if (k is null) continue;
            foreach (var id in k.GetSubKeyNames())
            {
                using var c = k.OpenSubKey(id);
                var stub = c?.GetValue("StubPath") as string;
                if (string.IsNullOrWhiteSpace(stub) || c!.GetValue("IsInstalled") is int i && i == 0) continue;
                var name = c.GetValue(null) as string;
                if (name?.StartsWith('@') == true) name = Indirect.Load(name);
                yield return new AutostartEntry
                {
                    Id = $"activesetup|{root}\\{id}", Name = string.IsNullOrWhiteSpace(name) ? id : name!, Source = SourceKind.ActiveSetup,
                    Location = $@"{root}\{id}", Command = stub, ImagePath = CommandLine.ExtractPath(Environment.ExpandEnvironmentVariables(stub)),
                    MachineWide = true, State = EntryState.Enabled, CanToggle = false, NeedsAdmin = true,
                };
            }
        }
    }

    /// <summary>WMI event subscriptions that run a command or script. Windows itself uses none of these kinds
    /// for ordinary work, so each one is shown under "Needs a look". Reading needs admin.</summary>
    public static IEnumerable<AutostartEntry> ScanWmi()
    {
        if (!Elevation.IsAdmin) yield break;
        var found = new List<AutostartEntry>();
        try
        {
            using (var s = new ManagementObjectSearcher(@"root\subscription", "SELECT Name, CommandLineTemplate, ExecutablePath FROM CommandLineEventConsumer"))
                foreach (ManagementObject o in s.Get())
                {
                    var cmd = o["CommandLineTemplate"]?.ToString() ?? o["ExecutablePath"]?.ToString() ?? "";
                    found.Add(Wmi(o["Name"]?.ToString() ?? "WMI", cmd, CommandLine.ExtractPath(cmd)));
                }
            using (var s = new ManagementObjectSearcher(@"root\subscription", "SELECT Name, ScriptFileName, ScriptingEngine FROM ActiveScriptEventConsumer"))
                foreach (ManagementObject o in s.Get())
                    found.Add(Wmi(o["Name"]?.ToString() ?? "WMI", $"{o["ScriptingEngine"]} {o["ScriptFileName"]}".Trim(), o["ScriptFileName"]?.ToString()));
        }
        catch (Exception ex) when (ex is ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            ErrorLog.Write(ex, "WMI subscriptions");
        }
        foreach (var e in found) yield return e;
    }

    static AutostartEntry Wmi(string name, string cmd, string? path) => new()
    {
        Id = $"wmi|{name}", Name = name, Source = SourceKind.Wmi, Location = @"root\subscription", Command = cmd, ImagePath = path,
        MachineWide = true, State = EntryState.Enabled, CanToggle = false, NeedsAdmin = true,
        Note = Loc.T("Runs when a Windows event happens. Legitimate tools rarely use this; malware often does. Search the name before trusting it.",
                     "Bir Windows olayı olunca çalışır. Meşru araçlar bunu nadiren kullanır; kötü amaçlı yazılımlar sık kullanır. Güvenmeden önce adını ara."),
    };

    /// <summary>Deep hooks Autoruns lists: LSA packages, print monitors, network providers, Boot Execute.
    /// Read-only; the scanner keeps only entries that are not part of Windows, so normally nothing shows.</summary>
    public static IEnumerable<AutostartEntry> ScanExpert()
    {
        var sys = Environment.SystemDirectory;
        string Dll(string n) => Path.IsPathRooted(n) ? Environment.ExpandEnvironmentVariables(n)
            : Path.Combine(sys, Path.HasExtension(n) ? n : n + ".dll");
        AutostartEntry E(string id, string name, string where, string cmd, string? path) => new()
        {
            Id = "expert|" + id, Name = name, Source = SourceKind.Expert, Location = where, Command = cmd, ImagePath = path,
            MachineWide = true, State = EntryState.Enabled, CanToggle = false, NeedsAdmin = true,
        };
        var list = new List<AutostartEntry>();

        const string lsa = @"HKLM\SYSTEM\CurrentControlSet\Control\Lsa";
        using (var k = RegistryUtil.Open(lsa))
            foreach (var v in new[] { "Authentication Packages", "Notification Packages", "Security Packages" })
                foreach (var n in (k?.GetValue(v) as string[] ?? []).Where(x => !string.IsNullOrWhiteSpace(x) && x != "\"\""))
                    list.Add(E($"lsa|{v}|{n}", $"LSA: {n}", $@"{lsa} ({v})", n, Dll(n)));

        const string mon = @"HKLM\SYSTEM\CurrentControlSet\Control\Print\Monitors";
        using (var k = RegistryUtil.Open(mon))
            foreach (var n in k?.GetSubKeyNames() ?? [])
            {
                using var c = k!.OpenSubKey(n);
                if (c?.GetValue("Driver") is string d && d.Length > 0) list.Add(E($"print|{n}", n, $@"{mon}\{n}", d, Dll(d)));
            }

        using (var k = RegistryUtil.Open(@"HKLM\SYSTEM\CurrentControlSet\Control\NetworkProvider\Order"))
            foreach (var n in (k?.GetValue("ProviderOrder") as string ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var where = $@"HKLM\SYSTEM\CurrentControlSet\Services\{n}\NetworkProvider";
                using var c = RegistryUtil.Open(where);
                if (c?.GetValue("ProviderPath") is string d) list.Add(E($"netprov|{n}", (c.GetValue("Name") as string) ?? n, where, d, Dll(d)));
            }

        const string sm = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager";
        using (var k = RegistryUtil.Open(sm))
            foreach (var n in (k?.GetValue("BootExecute") as string[] ?? []).Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                if (n.Trim().Equals("autocheck autochk *", StringComparison.OrdinalIgnoreCase)) continue;
                var exe = n.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).SkipWhile(w => w is "autocheck" or "autoconv").FirstOrDefault() ?? n;
                list.Add(E($"bootexec|{n}", "Boot Execute: " + exe, $@"{sm} (BootExecute)", n, Path.Combine(sys, exe.EndsWith(".exe") ? exe : exe + ".exe")));
            }
        // Explorer: icon overlays and ShellExecute hooks load into every Explorer window.
        const string ex = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer";
        using (var k = RegistryUtil.Open(ex + @"\ShellIconOverlayIdentifiers"))
            foreach (var n in k?.GetSubKeyNames() ?? [])
            {
                using var c = k!.OpenSubKey(n);
                if (c?.GetValue(null) is string clsid && Inproc(clsid) is { } dll)
                    list.Add(E($"overlay|{n}", Loc.T("Icon overlay: ", "Simge katmanı: ") + n.Trim(), $@"{ex}\ShellIconOverlayIdentifiers\{n}", clsid, dll));
            }
        using (var k = RegistryUtil.Open(ex + @"\ShellExecuteHooks"))
            foreach (var clsid in k?.GetValueNames() ?? [])
                if (Inproc(clsid) is { } dll) list.Add(E($"sehook|{clsid}", "ShellExecute hook: " + Path.GetFileName(dll), $@"{ex}\ShellExecuteHooks", clsid, dll));

        // Audio/video codecs every media app loads.
        foreach (var root in new[] { @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Drivers32", @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows NT\CurrentVersion\Drivers32" })
            using (var k = RegistryUtil.Open(root))
                foreach (var n in k?.GetValueNames() ?? [])
                    if (k!.GetValue(n) is string d && d.Contains('.') && (n.StartsWith("msacm", StringComparison.OrdinalIgnoreCase) || n.StartsWith("vidc", StringComparison.OrdinalIgnoreCase)))
                        list.Add(E($"codec|{root}|{n}", "Codec: " + n, root, d,
                            root.Contains("WOW6432") && !Path.IsPathRooted(d) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), d) : Dll(d)));

        // Winsock: name-space providers and layered providers sit inside every network connection.
        foreach (var cat in new[] { "NameSpace_Catalog5", "Protocol_Catalog9" })
        {
            var root = $@"HKLM\SYSTEM\CurrentControlSet\Services\WinSock2\Parameters\{cat}\Catalog_Entries";
            using var k = RegistryUtil.Open(root);
            foreach (var n in k?.GetSubKeyNames() ?? [])
            {
                using var c = k!.OpenSubKey(n);
                var path = c?.GetValue("LibraryPath") as string
                           ?? (c?.GetValue("PackedCatalogItem") is byte[] b ? System.Text.Encoding.ASCII.GetString(b).Split('\0')[0] : null);
                if (string.IsNullOrWhiteSpace(path)) continue;
                var full = Environment.ExpandEnvironmentVariables(path);
                list.Add(E($"winsock|{cat}|{n}", "Winsock: " + ((c!.GetValue("DisplayString") as string) ?? Path.GetFileName(full)), $@"{root}\{n}", path, full));
            }
        }
        // Several Winsock entries share a DLL; one row each is enough.
        return list.DistinctBy(e => e.Id.StartsWith("expert|winsock") ? "ws|" + e.ImagePath : e.Id, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // Shipped inside Windows but stamped with the original maker's name (MP3 and Cinepak codecs).
    static readonly HashSet<string> InboxThirdParty = new(StringComparer.OrdinalIgnoreCase) { "l3codeca.acm", "l3codecp.acm", "iccvid.dll" };

    public static bool IsInboxThirdParty(string? path) =>
        path is not null && InboxThirdParty.Contains(Path.GetFileName(path))
        && Path.GetDirectoryName(path) is { } d
        && (d.Equals(Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase) || d.Equals(Environment.GetFolderPath(Environment.SpecialFolder.SystemX86), StringComparison.OrdinalIgnoreCase));

    static string? Inproc(string clsid)
    {
        using var k = RegistryUtil.Open($@"HKCR\CLSID\{clsid}\InprocServer32");
        return k?.GetValue(null) is string p && p.Length > 0 ? CommandLine.ExtractPath(Environment.ExpandEnvironmentVariables(p)) ?? p : null;
    }
}
