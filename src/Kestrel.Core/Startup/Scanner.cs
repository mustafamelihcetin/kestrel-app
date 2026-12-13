using Microsoft.Win32;

namespace Kestrel.Core.Startup;

/// <summary>Reads every autostart location Kestrel knows. Nothing here needs admin; locations the
/// user cannot read are skipped and reported.</summary>
public static class Scanner
{
    static readonly (string path, bool machine)[] RunKeys =
    [
        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\Run", false),
        (@"HKCU\Software\Microsoft\Windows\CurrentVersion\RunOnce", false),
        (@"HKLM\Software\Microsoft\Windows\CurrentVersion\Run", true),
        (@"HKLM\Software\Microsoft\Windows\CurrentVersion\RunOnce", true),
        (@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", true),
        (@"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce", true),
    ];

    public static List<AutostartEntry> ScanAll(List<string>? skipped = null)
    {
        var all = new List<AutostartEntry>();
        void Try(string what, Func<IEnumerable<AutostartEntry>> f)
        {
            try { all.AddRange(f()); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or System.Runtime.InteropServices.COMException
                                       or IOException or InvalidOperationException)
            {
                // One unreadable source never hides the others.
                skipped?.Add(what);
                ErrorLog.Write(ex, "Scan " + what);
            }
        }
        Try("Run", ScanRunKeys);
        Try("Startup folders", ScanStartupFolders);
        Try("Scheduled tasks", TaskSource.Scan);
        var keep = History.Journal.Shared.Records.Where(r => !r.Undone).Select(r => r.Data.GetValueOrDefault("target")).OfType<string>().ToHashSet();
        Try("Services", () => ScanServices(drivers: false, keep));
        Try("Drivers", () => ScanServices(drivers: true));
        Try("Winlogon", ScanWinlogon);
        Try("Image hijacks", ScanIfeo);
        Try("Office add-ins", MoreSources.ScanOfficeAddins);
        Try("Policy Run", MoreSources.ScanPolicyRun);
        Try("Active Setup", MoreSources.ScanActiveSetup);
        Try("WMI", MoreSources.ScanWmi);

        Try("Expert", MoreSources.ScanExpert);

        Parallel.ForEach(all, e => { Classifier.Fill(e); KnownEntries.Annotate(e); });
        // Deep hooks only matter when something other than Windows sits in them.
        all.RemoveAll(e => e.Source == SourceKind.Expert && (e.Trust == TrustClass.Windows || MoreSources.IsInboxThirdParty(e.ImagePath)));
        return all;
    }

    public static IEnumerable<AutostartEntry> ScanRunKeys()
    {
        foreach (var (path, machine) in RunKeys)
        {
            using var k = RegistryUtil.Open(path);
            if (k is null) continue;
            bool once = path.EndsWith("RunOnce");
            var approvedKey = (machine ? "HKLM\\" : "HKCU\\") + StartupApproved.UserKey + "\\" + StartupApproved.SubkeyFor(path);
            using var ak = RegistryUtil.Open(approvedKey);
            foreach (var name in k.GetValueNames())
            {
                if (name == "") continue;
                var cmd = k.GetValue(name)?.ToString() ?? "";
                var approved = ak?.GetValue(name) as byte[];
                yield return new AutostartEntry
                {
                    Id = $"run|{path}|{name}",
                    Name = name,
                    Source = SourceKind.RunKey,
                    Location = path + (once ? "" : ""),
                    Command = cmd,
                    ImagePath = CommandLine.ExtractPath(cmd),
                    MachineWide = machine,
                    State = StartupApproved.IsEnabled(approved) ? EntryState.Enabled : EntryState.Disabled,
                    CanToggle = !once,
                    CanDelay = !once,
                    NeedsAdmin = machine,
                    Data = { ["key"] = path, ["value"] = name, ["approvedKey"] = approvedKey },
                };
            }
        }
    }

    public static IEnumerable<AutostartEntry> ScanStartupFolders()
    {
        var folders = new[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.Startup), false),
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), true),
        };
        foreach (var (dir, machine) in folders)
        {
            if (!Directory.Exists(dir)) continue;
            var approvedKey = (machine ? "HKLM\\" : "HKCU\\") + StartupApproved.UserKey + "\\StartupFolder";
            using var ak = RegistryUtil.Open(approvedKey);
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var fn = Path.GetFileName(file);
                if (fn.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                var (target, args) = Shortcut.Resolve(file);
                yield return new AutostartEntry
                {
                    Id = $"folder|{file}",
                    Name = Path.GetFileNameWithoutExtension(file),
                    Source = SourceKind.StartupFolder,
                    Location = dir,
                    Command = (target ?? file) + (string.IsNullOrEmpty(args) ? "" : " " + args),
                    ImagePath = target ?? file,
                    MachineWide = machine,
                    State = StartupApproved.IsEnabled(ak?.GetValue(fn) as byte[]) ? EntryState.Enabled : EntryState.Disabled,
                    CanDelay = true,
                    NeedsAdmin = machine,
                    Data = { ["file"] = file, ["value"] = fn, ["approvedKey"] = approvedKey },
                };
            }
        }
    }

    public static IEnumerable<AutostartEntry> ScanServices(bool drivers, HashSet<string>? keep = null)
    {
        using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
        if (services is null) yield break;
        // Which services are running right now, read once (WinToys-style "is it actually running?").
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!drivers)
            try
            {
                foreach (var sc in System.ServiceProcess.ServiceController.GetServices())
                    using (sc) if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Running) running.Add(sc.ServiceName);
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        foreach (var name in services.GetSubKeyNames())
        {
            RegistryKey? s;
            try { s = services.OpenSubKey(name); }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { continue; }
            using var _ = s;
            if (s?.GetValue("Type") is not int type || s.GetValue("Start") is not int start) continue;
            bool isDriver = (type & 0x3) != 0;      // kernel or file-system driver
            bool isService = (type & 0x30) != 0;    // own or shared process
            if (drivers ? !isDriver : !isService) continue;
            // boot/system/auto only, plus services Kestrel set to manual (so they can be turned back on)
            bool keptByUs = !drivers && start == 3 && keep?.Contains("service|" + name) == true;
            if (drivers ? start > 2 : start != 2 && !keptByUs) continue;
            var image = s.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString() ?? "";
            // Drivers without an ImagePath load from System32\drivers\<name>.sys.
            string? path = image.Length == 0 && drivers
                ? Path.Combine(Environment.SystemDirectory, "drivers", name + ".sys")
                : CommandLine.ExtractPath(image);
            if (!drivers && path is not null && Path.GetFileName(path).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase))
            {
                string? dll = null;
                try { using var p = s.OpenSubKey("Parameters"); dll = p?.GetValue("ServiceDll")?.ToString(); }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { }
                if (dll is not null) path = CommandLine.ExtractPath(dll);
            }
            var display = s.GetValue("DisplayName")?.ToString() ?? name;
            if (display.StartsWith('@')) display = Indirect.Load(display) ?? name;
            bool delayed = s.GetValue("DelayedAutostart") is int d && d == 1;
            yield return new AutostartEntry
            {
                Id = $"{(drivers ? "driver" : "service")}|{name}",
                Name = display,
                Source = drivers ? SourceKind.Driver : SourceKind.Service,
                Location = @"HKLM\SYSTEM\CurrentControlSet\Services\" + name,
                Command = image,
                ImagePath = path,
                MachineWide = true,
                State = keptByUs ? EntryState.Disabled : delayed ? EntryState.Delayed : EntryState.Enabled,
                CanToggle = !drivers,
                CanDelay = !drivers && !delayed,
                NeedsAdmin = true,
                Description = Indirect.Load(s.GetValue("Description")?.ToString()) ?? "",
                Data = { ["service"] = name, ["start"] = start.ToString(), ["running"] = drivers ? "" : running.Contains(name).ToString() },
            };
        }
    }

    public static IEnumerable<AutostartEntry> ScanWinlogon()
    {
        const string key = @"HKLM\Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
        using var k = RegistryUtil.Open(key);
        if (k is null) yield break;
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Shell"] = "explorer.exe",
            ["Userinit"] = @"C:\Windows\system32\userinit.exe,",
        };
        foreach (var (name, def) in defaults)
        {
            var v = k.GetValue(name)?.ToString();
            if (v is null) continue;
            bool isDefault = string.Equals(v.Trim(), def, StringComparison.OrdinalIgnoreCase)
                || string.Equals(v.Trim().TrimEnd(','), def.TrimEnd(','), StringComparison.OrdinalIgnoreCase);
            yield return new AutostartEntry
            {
                Id = $"winlogon|{name}",
                Name = $"Winlogon {name}",
                Source = SourceKind.Winlogon,
                Location = key,
                Command = v,
                ImagePath = CommandLine.ExtractPath(v.Split(',')[0]),
                MachineWide = true,
                CanToggle = false,
                NeedsAdmin = true,
                Description = isDefault ? Loc.T("Windows default", "Windows varsayılanı") : Loc.T("Changed from the Windows default", "Windows varsayılanından farklı"),
                Data = { ["default"] = isDefault.ToString() },
            };
        }
        // AppInit_DLLs: loaded into every GUI process. Empty on a healthy PC.
        using var w = RegistryUtil.Open(@"HKLM\Software\Microsoft\Windows NT\CurrentVersion\Windows");
        var appInit = w?.GetValue("AppInit_DLLs")?.ToString();
        if (!string.IsNullOrWhiteSpace(appInit))
            yield return new AutostartEntry
            {
                Id = "appinit|AppInit_DLLs",
                Name = "AppInit_DLLs",
                Source = SourceKind.AppInit,
                Location = @"HKLM\Software\Microsoft\Windows NT\CurrentVersion\Windows",
                Command = appInit,
                ImagePath = CommandLine.ExtractPath(appInit.Split(',', ' ')[0]),
                MachineWide = true,
                CanToggle = false,
                NeedsAdmin = true,
            };
    }

    /// <summary>Image File Execution Options "Debugger" values: whatever is set there runs instead of the program.</summary>
    public static IEnumerable<AutostartEntry> ScanIfeo()
    {
        const string key = @"HKLM\Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
        using var k = RegistryUtil.Open(key);
        if (k is null) yield break;
        foreach (var exe in k.GetSubKeyNames())
        {
            RegistryKey? s;
            try { s = k.OpenSubKey(exe); }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { continue; }
            using var _ = s;
            var dbg = s?.GetValue("Debugger")?.ToString();
            if (string.IsNullOrWhiteSpace(dbg)) continue;
            yield return new AutostartEntry
            {
                Id = $"ifeo|{exe}",
                Name = exe,
                Source = SourceKind.ImageHijack,
                Location = key + "\\" + exe,
                Command = dbg,
                ImagePath = CommandLine.ExtractPath(dbg),
                MachineWide = true,
                NeedsAdmin = true,
                Description = Loc.T($"Runs instead of {exe}", $"{exe} yerine çalışır"),
                Data = { ["key"] = key + "\\" + exe, ["value"] = "Debugger" },
            };
        }
    }
}
