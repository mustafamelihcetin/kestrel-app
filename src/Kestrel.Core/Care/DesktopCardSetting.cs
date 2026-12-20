using Microsoft.Win32;

namespace Kestrel.Core.Care;

/// <summary>The desktop card starts with Windows through the user's own Run key, so it needs no admin.</summary>
public static class DesktopCardSetting
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = AppId.Name + " Card";

    /// <summary>Shows or hides the card now and remembers it for the next sign-in (used by Settings and the tray menu).</summary>
    public static void Turn(bool on, string exe)
    {
        Set(on, exe);
        if (on) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, "--card") { UseShellExecute = false });
        else if (System.Threading.EventWaitHandle.TryOpenExisting(CloseEventName, out var ev)) { ev.Set(); ev.Dispose(); }
    }
    public static string CloseEventName => AppId.Name + ".Card.Close." + Environment.UserName;

    public static bool IsOn
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(ValueName) is string; }
    }

    public static void Set(bool on, string exe)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(ValueName, $"\"{exe}\" --card");
        else k.DeleteValue(ValueName, false);
    }
}
