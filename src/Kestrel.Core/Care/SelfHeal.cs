using System.Security;
using Kestrel.Core.Startup;

namespace Kestrel.Core.Care;

/// <summary>If Kestrel was moved or reinstalled, its own scheduled tasks would point to the old exe.
/// On start, re-register them with the current path.</summary>
public static class SelfHeal
{
    public static void Run()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is null || exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase)) return;
            foreach (var (task, set) in new (string, Action<bool, string>)[] { (Automation.WeeklyTask, Automation.SetWeekly), (Automation.WatchTask, Automation.SetWatch) })
            {
                var current = Automation.ExePath(task);
                if (current is not null && !string.Equals(current, exe, StringComparison.OrdinalIgnoreCase)) set(true, exe);
            }
            // The no-prompt task from an older version passes any arguments on: re-register it with the page-only marker.
            if (Elevation.IsAdmin && AdminTask.IsSafeLocation(exe) && AdminTask.IsOutdated) AdminTask.Enable(exe);
        }
        catch (Exception ex) { ErrorLog.Write(ex, "SelfHeal"); }
        RemoveOldUserCopy(Environment.ProcessPath);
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
