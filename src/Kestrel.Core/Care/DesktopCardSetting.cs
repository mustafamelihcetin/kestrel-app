using Microsoft.Win32;

namespace Kestrel.Core.Care;

/// <summary>The desktop card starts with Windows through the user's own Run key, so it needs no admin.</summary>
public static class DesktopCardSetting
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "Kestrel Card";
    public static string CloseEventName => "Kestrel.Card.Close." + Environment.UserName;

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
