using System.Windows;
using System.Windows.Media;
using Kestrel.Core;
using Microsoft.Win32;

namespace Kestrel;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // QA hook: --theme light|dark forces a theme without touching Windows settings.
        var theme = e.Args.SkipWhile(a => a != "--theme").Skip(1).FirstOrDefault();
        if (theme is "light" or "dark") { ThemeMode = theme == "light" ? ThemeMode.Light : ThemeMode.Dark; _forcedLight = theme == "light"; }
        ApplyPalette();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.Invoke(ApplyPalette);


        if (e.Args.Contains("--maintain")) { WatchCheck.Maintain(); Shutdown(); return; }
        if (e.Args.Contains("--check")) { ShutdownMode = ShutdownMode.OnExplicitShutdown; WatchCheck.Run(); return; }

        var page = e.Args.SkipWhile(a => a != "--page").Skip(1).FirstOrDefault();
        new MainWindow(page).Show();
    }

    /// <summary>Kestrel amber, tuned per theme so text on it and it on surfaces pass WCAG AA.</summary>
    public void ApplyPalette()
    {
        bool hc = SystemParameters.HighContrast;
        bool light = _forcedLight ?? IsLightTheme();
        Color accent = hc ? SystemColors.HighlightColor : light ? Color.FromRgb(0x9A, 0x5B, 0x0B) : Color.FromRgb(0xF2, 0xA9, 0x3B);
        Set("Accent", accent);
        Set("AccentSoft", Color.FromArgb(0x33, accent.R, accent.G, accent.B));
        Set("Success", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0x0F, 0x7B, 0x45) : Color.FromRgb(0x4C, 0xC3, 0x8A));
        Set("Caution", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0x9A, 0x5B, 0x0B) : Color.FromRgb(0xF2, 0xA9, 0x3B));
        Set("Critical", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xFF, 0x7A, 0x6E));
        Set("Info", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0x00, 0x5F, 0xB8) : Color.FromRgb(0x6E, 0xB6, 0xFF));
        Resources["OnAccent"] = new SolidColorBrush(hc ? SystemColors.HighlightTextColor : light ? Colors.White : Color.FromRgb(0x1A, 0x12, 0x05));
    }

    bool? _forcedLight;

    void Set(string key, Color c) => Resources[key] = new SolidColorBrush(c);

    static bool IsLightTheme()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is int v && v == 1;
    }
}
