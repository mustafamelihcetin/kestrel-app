using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Kestrel.Core.Startup;
using Microsoft.Win32;

namespace Kestrel.Core.Apps;

public sealed class InstalledApp
{
    public required string Name { get; init; }
    public string Publisher { get; init; } = "";
    public string Version { get; init; } = "";
    public long SizeBytes { get; init; }
    public DateTime? Installed { get; init; }
    public string InstallLocation { get; init; } = "";
    public string UninstallString { get; init; } = "";
    public string QuietUninstallString { get; init; } = "";
    public string? IconPath { get; init; }
    public required string RegistryKey { get; init; }
    public bool MachineWide { get; init; }
    /// <summary>Its uninstaller file is gone: the normal uninstall can't work (BCU calls these orphans).</summary>
    public bool Broken { get; init; }
    /// <summary>Drivers, runtimes and SDK parts: other programs need them, so they're listed apart.</summary>
    public bool IsComponent { get; init; }
    /// <summary>Size measured from the install folder when the installer didn't report one.</summary>
    public bool SizeMeasured { get; set; }
    public long MeasuredBytes { get; set; }
    public long Bytes => SizeBytes > 0 ? SizeBytes : MeasuredBytes;
}

/// <summary>Programs from the three Uninstall keys, the same list Settings › Apps shows for desktop apps.</summary>
public static partial class InstalledApps
{
    static readonly string[] Keys =
    [
        @"HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall",
    ];

    public static List<InstalledApp> Read()
    {
        var list = new List<InstalledApp>();
        foreach (var root in Keys)
        {
            using var k = RegistryUtil.Open(root);
            if (k is null) continue;
            foreach (var sub in k.GetSubKeyNames())
            {
                try
                {
                    using var a = k.OpenSubKey(sub);
                    if (a is null) continue;
                    var name = a.GetValue("DisplayName")?.ToString()?.Trim();
                    if (string.IsNullOrEmpty(name)) continue;
                    if (a.GetValue("SystemComponent") is int sc && sc == 1) continue;
                    if (a.GetValue("ParentKeyName") is not null) continue; // an update of another product
                    var rel = a.GetValue("ReleaseType")?.ToString();
                    if (rel is "Update" or "Hotfix" or "Security Update") continue;
                    var uninstall = a.GetValue("UninstallString")?.ToString() ?? "";
                    if (uninstall.Length == 0) continue;
                    var publisher = a.GetValue("Publisher")?.ToString()?.Trim() ?? "";
                    var location = a.GetValue("InstallLocation")?.ToString()?.Trim().Trim('"') ?? "";
                    list.Add(new InstalledApp
                    {
                        Name = name,
                        Broken = UninstallerMissing(uninstall),
                        IsComponent = IsComponentName(name, publisher),
                        Publisher = a.GetValue("Publisher")?.ToString()?.Trim() ?? "",
                        Version = a.GetValue("DisplayVersion")?.ToString()?.Trim() ?? "",
                        SizeBytes = a.GetValue("EstimatedSize") is int kb ? kb * 1024L : 0,
                        Installed = ParseDate(a.GetValue("InstallDate")?.ToString()),
                        InstallLocation = a.GetValue("InstallLocation")?.ToString()?.Trim().Trim('"') ?? "",
                        UninstallString = uninstall,
                        QuietUninstallString = a.GetValue("QuietUninstallString")?.ToString() ?? "",
                        IconPath = IconFrom(a.GetValue("DisplayIcon")?.ToString()) ?? GuessIcon(location, name, uninstall),
                        RegistryKey = root + "\\" + sub,
                        MachineWide = root.StartsWith("HKLM"),
                    });
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException) { }
            }
        }
        // The same product is often listed under both views; keep one.
        return list.GroupBy(a => (a.Name.ToLowerInvariant(), a.Version))
            .Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>True only when the uninstaller is a file path that provably doesn't exist (MSI and odd commands count as present).</summary>
    internal static bool UninstallerMissing(string cmd, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        if (cmd.Contains("msiexec", StringComparison.OrdinalIgnoreCase) || cmd.Contains("rundll32", StringComparison.OrdinalIgnoreCase)) return false;
        var exe = CommandLine.ExtractPath(Environment.ExpandEnvironmentVariables(cmd));
        if (string.IsNullOrEmpty(exe) || !Path.IsPathRooted(exe)) return false;
        // Protected places can look empty without rights; never call those broken.
        if (exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return false;
        return !exists(exe);
    }

    [GeneratedRegex(@"redistributable|runtime|\bsdk\b|driver|chipset|compatibility database|visual c\+\+|\.net (desktop |asp\.net )?runtime|windows (app|software) development kit|vs_|targeting pack|hosting bundle|webview2", RegexOptions.IgnoreCase)]
    private static partial Regex ComponentName();

    internal static bool IsComponentName(string name, string publisher) => ComponentName().IsMatch(name);

    /// <summary>No DisplayIcon: use the main program in the install folder, else the uninstaller's icon.</summary>
    static string? GuessIcon(string location, string name, string uninstall)
    {
        try
        {
            if (location.Length > 3 && Directory.Exists(location))
            {
                var exes = Directory.EnumerateFiles(location, "*.exe").Where(f => !Path.GetFileName(f).StartsWith("unins", StringComparison.OrdinalIgnoreCase)).ToList();
                var first = Leftovers.Normalize(name).Split(' ').FirstOrDefault() ?? "";
                var best = exes.FirstOrDefault(f => first.Length > 1 && Leftovers.Normalize(Path.GetFileNameWithoutExtension(f)).Contains(first)) ?? exes.FirstOrDefault();
                if (best is not null) return best;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
        var u = CommandLine.ExtractPath(Environment.ExpandEnvironmentVariables(uninstall));
        return u is not null && File.Exists(u) && !u.Contains("msiexec", StringComparison.OrdinalIgnoreCase) ? u : null;
    }

    /// <summary>Fills in sizes the installers didn't report, from the install folder. Slow; run off the UI thread.</summary>
    public static void MeasureMissing(IEnumerable<InstalledApp> apps)
    {
        Parallel.ForEach(apps.Where(a => a.SizeBytes == 0 && a.InstallLocation.Length > 3 && Directory.Exists(a.InstallLocation) && !Leftovers.IsProtected(a.InstallLocation)),
            new ParallelOptions { MaxDegreeOfParallelism = 4 }, a => { a.MeasuredBytes = Cleanup.DiskMap.Size(a.InstallLocation).bytes; a.SizeMeasured = true; });
    }

    internal static DateTime? ParseDate(string? s) =>
        s is { Length: 8 } && DateTime.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    static string? IconFrom(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var p = s.Trim().Trim('"');
        int comma = p.LastIndexOf(',');
        if (comma > 2) p = p[..comma];
        p = Environment.ExpandEnvironmentVariables(p.Trim('"'));
        return File.Exists(p) ? p : null;
    }

    /// <summary>Runs the program's own uninstaller and waits for it. MSI installs are switched from
    /// /I (repair) to /X (remove).</summary>
    public static async Task<int> Uninstall(InstalledApp app, bool quiet = false, int graceSeconds = 120)
    {
        // Only the app's own declared quiet command; Kestrel never guesses silent switches.
        var cmd = (quiet && app.QuietUninstallString.Trim().Length > 0 ? app.QuietUninstallString : app.UninstallString).Trim();
        var m = MsiGuid().Match(cmd);
        ProcessStartInfo psi;
        // A launcher link (steam://uninstall/…): handed to Explorer, so it reaches the launcher already running as the
        // user instead of starting a second copy with Kestrel's admin rights.
        var link = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(a => a.Trim('"')).FirstOrDefault(a => a.Contains("://"));
        if (link is not null && Launcher(app) is not null)
            psi = new ProcessStartInfo("explorer.exe", "\"" + link + "\"");
        else if (cmd.Contains("msiexec", StringComparison.OrdinalIgnoreCase) && m.Success)
            psi = new ProcessStartInfo("msiexec.exe", $"/X{m.Value}");
        else
        {
            var exe = CommandLine.ExtractPath(cmd) ?? cmd;
            var args = cmd.StartsWith('"') ? cmd[(cmd.IndexOf('"', 1) + 1)..].Trim()
                : cmd.Length > exe.Length && cmd.StartsWith(exe, StringComparison.OrdinalIgnoreCase) ? cmd[exe.Length..].Trim() : "";
            psi = new ProcessStartInfo(exe, args);
        }
        psi.UseShellExecute = true; // lets the uninstaller ask for elevation itself
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Uninstaller did not start");
        await p.WaitForExitAsync();
        // Many uninstallers copy themselves to %TEMP% and exit at once; give the real one time to finish.
        for (int i = 0; i < graceSeconds && StillInstalled(app); i++) await Task.Delay(1000);
        return p.ExitCode;
    }

    public static bool StillInstalled(InstalledApp app) => RegistryUtil.KeyExists(app.RegistryKey);

    static readonly (string Token, string Name)[] Launchers =
    [
        ("steam://", "Steam"), ("gfclient://", "Gameforge"), ("com.epicgames.launcher://", "Epic Games"), ("uplay://", "Ubisoft Connect"),
        ("origin2://", "EA app"), ("eadesktop", "EA app"), ("battlenet://", "Battle.net"), ("Battle.net", "Battle.net"),
        ("goggalaxy://", "GOG Galaxy"), ("Rockstar Games\\Launcher", "Rockstar Games Launcher"),
    ];

    /// <summary>The game launcher that removes this program in its own window (Steam, Gameforge…), or null.
    /// Those uninstallers only pass the request on and return at once; the user confirms in the launcher.</summary>
    public static string? Launcher(InstalledApp app)
    {
        var cmd = app.UninstallString;
        foreach (var (token, name) in Launchers)
            if (cmd.Contains(token, StringComparison.OrdinalIgnoreCase)) return name;
        return cmd.Contains("://") ? Path.GetFileNameWithoutExtension(CommandLine.ExtractPath(cmd) ?? "") is { Length: > 0 } exe ? exe : null : null;
    }

    [GeneratedRegex(@"\{[0-9A-Fa-f\-]{36}\}")]
    private static partial Regex MsiGuid();
}
