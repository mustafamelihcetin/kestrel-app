using System.Security;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>If Kestrel was moved or reinstalled, its own scheduled tasks would point to the old exe.
/// On start, re-register them with the current path.</summary>
public static class SelfHeal
{
    public static void Run()
    {
        var exe = AppData.LaunchPath;
        if (exe is null || exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase)) return;
        // Each repair on its own: one that fails (say, a task an admin copy created) must not skip the rest.
        foreach (var (task, set) in new (string, Action<bool, string>)[] { (Automation.WeeklyTask, Automation.SetWeekly), (Automation.WatchTask, Automation.SetWatch) })
            Try("task " + task, () => { if (Stale(Automation.ExePath(task), exe)) set(true, exe); });
        Try("run key", () =>
        {
            if (Stale(RunTarget(AppPresence.ValueName), exe)) AppPresence.SetStartsWithWindows(true, exe);
            if (Stale(RunTarget(DesktopCardSetting.ValueName), exe)) DesktopCardSetting.Set(true, exe);
        });
        // The no-prompt task from an older version passes any arguments on: re-register it with the page-only marker.
        Try("admin task", () => { if (Elevation.IsAdmin && AdminTask.IsSafeLocation(exe) && AdminTask.IsOutdated) AdminTask.Enable(exe); });
        RemoveOldUserCopy(Environment.ProcessPath);
    }

    static void Try(string what, Action a)
    {
        try { a(); } catch (Exception ex) { ErrorLog.Write(ex, "SelfHeal " + what); }
    }

    /// <summary>Points at a Kestrel that is no longer there: a moved or removed copy, or an old Store version folder.
    /// Another copy that still exists (the setup copy next to a Store copy) is left alone, so the two never fight.</summary>
    internal static bool Stale(string? target, string exe) =>
        target is not null && !string.Equals(target, exe, StringComparison.OrdinalIgnoreCase)
        && (!File.Exists(target) || target.Contains(@"\Program Files\WindowsApps\", StringComparison.OrdinalIgnoreCase));

    /// <summary>The exe in a Run value such as "\"C:\...\Kestrel.exe\" --tray".</summary>
    static string? RunTarget(string valueName)
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        return k?.GetValue(valueName) is string s && s.StartsWith('"') && s.IndexOf('"', 1) is > 1 and var q ? s[1..q] : null;
    }

    /// <summary>After moving to Program Files, the old just-for-me folder can survive the installer
    /// (a file was still open). Once its uninstall entry is gone it is nobody's: remove it.</summary>
    internal static void RemoveOldUserCopy(string? exe, string? folder = null, string? uninstallKey = null)
    {
        try
        {
            if (!AdminTask.IsSafeLocation(exe)) return;
            folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Kestrel");
            uninstallKey ??= @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6C1E2B8A-4F7D-4E52-9B4C-2A8F0E6D7C31}_is1";
            if (!Directory.Exists(folder) || RegistryUtil.KeyExists(uninstallKey)) return;
            // Only a Kestrel folder: never delete something that merely has the same name.
            if (!File.Exists(Path.Combine(folder, "Kestrel.exe")) && !File.Exists(Path.Combine(folder, "Kestrel.dll"))) return;
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ErrorLog.Write(ex, "Remove old user copy"); }
    }
}
