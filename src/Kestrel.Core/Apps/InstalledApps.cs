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
                    list.Add(new InstalledApp
                    {
                        Name = name,
                        Publisher = a.GetValue("Publisher")?.ToString()?.Trim() ?? "",
                        Version = a.GetValue("DisplayVersion")?.ToString()?.Trim() ?? "",
                        SizeBytes = a.GetValue("EstimatedSize") is int kb ? kb * 1024L : 0,
                        Installed = ParseDate(a.GetValue("InstallDate")?.ToString()),
                        InstallLocation = a.GetValue("InstallLocation")?.ToString()?.Trim().Trim('"') ?? "",
                        UninstallString = uninstall,
                        QuietUninstallString = a.GetValue("QuietUninstallString")?.ToString() ?? "",
                        IconPath = IconFrom(a.GetValue("DisplayIcon")?.ToString()),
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
    public static async Task<int> Uninstall(InstalledApp app, bool quiet = false)
    {
        // Only the app's own declared quiet command; Kestrel never guesses silent switches.
        var cmd = (quiet && app.QuietUninstallString.Trim().Length > 0 ? app.QuietUninstallString : app.UninstallString).Trim();
        var m = MsiGuid().Match(cmd);
        ProcessStartInfo psi;
        if (cmd.Contains("msiexec", StringComparison.OrdinalIgnoreCase) && m.Success)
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
        for (int i = 0; i < 120 && StillInstalled(app); i++) await Task.Delay(1000);
        return p.ExitCode;
    }

    public static bool StillInstalled(InstalledApp app) => RegistryUtil.KeyExists(app.RegistryKey);

    [GeneratedRegex(@"\{[0-9A-Fa-f\-]{36}\}")]
    private static partial Regex MsiGuid();
}
