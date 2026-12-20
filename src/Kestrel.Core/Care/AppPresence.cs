using Microsoft.Win32;

namespace Kestrel.Core.Care;

/// <summary>Where Kestrel lives between uses: an icon by the clock (on by default; closing the window keeps it
/// there) and, if the user wants, a quiet start with Windows straight to that icon. Both are per user, no admin.</summary>
public static class AppPresence
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = AppId.Name;
    static string TrayOffFile => AppData.File("tray-off.txt");

    public static bool TrayOn
    {
        get => !File.Exists(TrayOffFile);
        set { try { if (value) File.Delete(TrayOffFile); else File.WriteAllText(TrayOffFile, DateTime.Now.ToString("O")); } catch (IOException) { } }
    }

    public static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(ValueName) is string; }
    }

    public static void SetStartsWithWindows(bool on, string exe)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(ValueName, $"\"{exe}\" --tray");
        else k.DeleteValue(ValueName, false);
    }
}
