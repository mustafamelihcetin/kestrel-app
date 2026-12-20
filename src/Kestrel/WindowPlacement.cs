using System.Text.Json;
using System.Windows;
using Kestrel.Core;

namespace Kestrel;

/// <summary>Remembers the window's size, position and maximised state between runs
/// (%LocalAppData%\Kestrel\window.json). A position on a monitor that's gone is ignored.</summary>
public static class WindowPlacement
{
    sealed record Saved(double Left, double Top, double Width, double Height, bool Maximized);

    static string FilePath => AppData.File("window.json");

    public static void Restore(Window w)
    {
        if (Environment.GetCommandLineArgs().Contains("--qa")) return; // test shots use the size they ask for
        try
        {
            if (!File.Exists(FilePath)) return;
            var s = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath));
            if (s is null || s.Width < w.MinWidth || s.Height < w.MinHeight) return;
            var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                                  SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var title = new Rect(s.Left + 40, s.Top, Math.Max(1, s.Width - 80), 40);
            w.Width = s.Width;
            w.Height = s.Height;
            if (screen.IntersectsWith(title)) // the title bar must be reachable
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = s.Left;
                w.Top = s.Top;
            }
            if (s.Maximized) w.WindowState = WindowState.Maximized;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
    }

    public static void Save(Window w)
    {
        if (Environment.GetCommandLineArgs().Contains("--qa")) return; // a test run must not move the user's window
        try
        {
            var b = w.WindowState == WindowState.Normal ? new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight) : w.RestoreBounds;
            if (b.IsEmpty || b.Width <= 0) return;
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Saved(b.Left, b.Top, b.Width, b.Height, w.WindowState == WindowState.Maximized)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
