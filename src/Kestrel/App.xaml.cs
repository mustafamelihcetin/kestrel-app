using System.Threading;
using System.Windows;
using System.Windows.Media;
using Kestrel.Core;
using Microsoft.Win32;

namespace Kestrel;

public partial class App : Application
{
    // One Kestrel per user: a second launch brings the first window forward instead.
    static readonly string InstanceName = Kestrel.Core.AppId.Name + ".SingleInstance." + Environment.UserName;
    Mutex? _instance;
    EventWaitHandle? _activate;

    readonly HashSet<string> _shownErrors = [];
    bool _showingError;

    /// <summary>QA/Store hook: --shot file.png draws the window at 1920×1080 into a PNG and exits, whatever the monitors are.</summary>
    static void Screenshot(Window w, string file)
    {
        // --shot-size WxH (logical px) for small-window checks; default 1280×720 → 1920×1080.
        var size = Environment.GetCommandLineArgs().SkipWhile(a => a != "--shot-size").Skip(1).FirstOrDefault()?.Split('x');
        w.Width = size?.Length == 2 && double.TryParse(size[0], out var sw) ? sw : 1280;
        w.Height = size?.Length == 2 && double.TryParse(size[1], out var sh) ? sh : 720; w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.ContentRendered += async (_, _) =>
        {
            if (w.WindowState != WindowState.Normal) // the remembered place may be a maximised window
            {
                double ww = w.Width, hh = w.Height;
                w.WindowState = WindowState.Normal; w.Width = ww; w.Height = hh;
            }
            var delay = Environment.GetCommandLineArgs().SkipWhile(a => a != "--shot-delay").Skip(1).FirstOrDefault();
            await Task.Delay(TimeSpan.FromSeconds(double.TryParse(delay, System.Globalization.CultureInfo.InvariantCulture, out var ds) ? ds : 15));
            if (w.Content is not FrameworkElement root) return;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var bg = (w.TryFindResource("SolidBackgroundFillColorBaseBrush") as Brush) ?? Brushes.Black;
                dc.DrawRectangle(bg, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            }
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth * 1.5), (int)(root.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
            bmp.Render(dv);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using (var fs = System.IO.File.Create(file)) enc.Save(fs);
            Current.Shutdown();
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        SessionEnding += (_, _) => Quitting = true; // signing out or shutting down must not be held by the tray
        base.OnStartup(e);
        // Started through the no-prompt admin task: whoever started it chose the arguments, so only a page may be opened.
        var args = Core.Care.AdminTask.FromTask(e.Args);
        DispatcherUnhandledException += (_, a) =>
        {
            ErrorLog.Write(a.Exception, "UI");
            _ = CrashReport.Send(a.Exception, Core.Updates.Current.ToString(3));
            a.Handled = true;
            if (_showingError) return; // one notice at a time; a repeating fault must not flood the screen
            // The same fault again (a timer that keeps failing) is logged and reported, but shown only once.
            var key = a.Exception.GetType().FullName + a.Exception.TargetSite?.Name;
            if (!_shownErrors.Add(key)) return;
            _showingError = true;
            try
            {
                // Never claims more than is known: whatever did change is listed in History.
                if (Core.Care.Prefs.CrashReports)
                    Kestrel.Controls.Dialog.Show(Loc.T("Something went wrong. Anything Kestrel changed is listed in History. The error was sent to the developer so it can be fixed.",
                                "Bir şeyler ters gitti. Kestrel'in yaptığı değişiklikler Geçmiş'te listelenir. Düzeltilmesi için hata geliştiriciye iletildi."),
                        "Kestrel", MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);
                else if (Kestrel.Controls.Dialog.Show(Loc.T("Something went wrong. Anything Kestrel changed is listed in History.\n\nSend this error to the developer so it can be fixed? Your name and folder paths are removed first.",
                                "Bir şeyler ters gitti. Kestrel'in yaptığı değişiklikler Geçmiş'te listelenir.\n\nDüzeltilmesi için bu hata geliştiriciye gönderilsin mi? Adın ve klasör yolları önce silinir."),
                        "Kestrel", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                    _ = CrashReport.Send(a.Exception, Core.Updates.Current.ToString(3), agreed: true);
            }
            finally { _showingError = false; }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception x) { ErrorLog.Write(x, "AppDomain"); CrashReport.Send(x, Core.Updates.Current.ToString(3)).Wait(TimeSpan.FromSeconds(4)); } };
        TaskScheduler.UnobservedTaskException += (_, a) => { ErrorLog.Write(a.Exception, "Task"); _ = CrashReport.Send(a.Exception, Core.Updates.Current.ToString(3)); a.SetObserved(); };

        // QA hook: --lang en|tr shows the UI in that language (Store screenshots).
        if (Arg(args, "--lang") is "en" or "tr") Loc.IsTurkish = Arg(args, "--lang") == "tr";
        else if (Core.Care.Prefs.Language is "en" or "tr") Loc.IsTurkish = Core.Care.Prefs.Language == "tr";
        // QA hook: --theme light|dark forces a theme without touching Windows settings.
        var theme = Arg(args, "--theme");
        SetTheme(theme is "light" or "dark" ? theme : Core.Care.Prefs.Theme);
        Kestrel.Controls.DropDownFix.Register();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.Invoke(() => { ApplyPalette(); MainWindow?.Dispatcher.Invoke(() => (MainWindow as MainWindow)?.ApplyTextScale()); });

        // The desktop card is its own small process with its own lock; it never asks for admin.
        if (args.Contains("--card")) { DesktopCard.Run(this); return; }

        // Headless runs from Kestrel's scheduled tasks don't take the single-instance lock.
        if (args.Contains("--maintain")) { WatchCheck.Maintain(); Shutdown(); return; }
        if (args.Contains("--uninstall")) { Core.Care.Uninstall.Run(); Shutdown(); return; }
        if (args.Contains("--enable-admin-task"))
        {
            try { Core.Care.AdminTask.EnableFromInstaller(Environment.ProcessPath); } catch (Exception ex) { ErrorLog.Write(ex, "Installer admin task"); }
            Shutdown(); return;
        }
        if (args.Contains("--check")) { ShutdownMode = ShutdownMode.OnExplicitShutdown; WatchCheck.Run(); return; }

        // QA runs (UI automation) next to the user's own Kestrel: no instance lock, no hand-over.
        if (args.Contains("--qa") && !Installed)
        {
            // QA: --shot-surface tray|dialog draws the tray menu or a question box into a PNG.
            if (Arg(args, "--shot-surface") is { } surface && Arg(args, "--shot") is { } surfaceShot)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                Window w = surface == "tray" ? new TrayMenu() : surface == "card" ? new DesktopCard() : new Window { Width = 10, Height = 10, ShowInTaskbar = false };
                w.Show();
                Dispatcher.BeginInvoke(async () =>
                {
                    if (surface == "dialog")
                    {
                        _ = Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); ShotOf(Current.Windows.OfType<Kestrel.Controls.Dialog>().First(), surfaceShot); Current.Shutdown(); });
                        Kestrel.Controls.Dialog.Show(null, Loc.T("Empty the Recycle Bin?\n\nThis can't be undone.", "Geri Dönüşüm Kutusu boşaltılsın mı?\n\nBu geri alınamaz."), "Kestrel", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                        return;
                    }
                    await Task.Delay(2500); ShotOf(w, surfaceShot); Current.Shutdown();
                });
                return;
            }
            Core.Care.SelfHeal.Run();
            var qa = new MainWindow(Arg(args, "--page"));
            if (Arg(args, "--shot") is { } qaShot) Screenshot(qa, qaShot);
            qa.Show();
            return;
        }

        // "Open as admin without asking": a normal start hands over to the elevated task and exits.
        if (!Elevation.IsAdmin && !args.Contains("--no-elevate") && !args.Contains("--tray") && Core.Care.AdminTask.TryRun($"--page {Arg(args, "--page") ?? "overview"}"))
        {
            Shutdown();
            return;
        }
        // Installed copy: ask for admin once at start (the Store copy opens without, and asks when a page needs it), as system tools (CCleaner and the like) do, so no page
        // has to offer it later. Saying no still opens Kestrel, with fewer powers and a small shield in the title bar.
        if (Installed && !Elevation.IsAdmin && !args.Contains("--tray") && !args.Contains("--no-elevate")
            && Elevation.RestartElevated($"--no-elevate --page {Arg(args, "--page") ?? "overview"}"))
        {
            Shutdown();
            return;
        }
        // One-time switch requested from Care (this run was started elevated for it).
        if (Arg(args, "--admin-task") is { } at && Elevation.IsAdmin)
        {
            try { if (at == "on") Core.Care.AdminTask.Enable(Environment.ProcessPath!); else Core.Care.AdminTask.Disable(); }
            catch (Exception ex) { ErrorLog.Write(ex, "AdminTask toggle"); }
        }

        // An elevated Kestrel owns objects a normal one may not open: treat that as "already running".
        bool first;
        try
        {
            _instance = new Mutex(true, InstanceName, out first);
            _activate = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Activate");
        }
        catch (UnauthorizedAccessException)
        {
            if (Arg(args, "--page") is { } ask) Core.PageRequest.Write(ask);
            try { if (EventWaitHandle.TryOpenExisting(InstanceName + ".Activate", out var ev)) ev.Set(); } catch { }
            Shutdown();
            return;
        }
        // An elevated restart must not be blocked by the instance it replaces, which is closing.
        if (!first && !Acquire(_instance, TimeSpan.FromSeconds(args.Contains("--page") ? 5 : 0)))
        {
            if (Arg(args, "--page") is { } ask) Core.PageRequest.Write(ask);
            _activate.Set();
            Shutdown();
            return;
        }
        new Thread(() =>
        {
            while (_activate.WaitOne())
                Dispatcher.BeginInvoke(ShowMain);
        }) { IsBackground = true }.Start();

        // Started with Windows: just the icon by the clock, scans warming in the background. No window, no prompt.
        if (args.Contains("--tray"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = new Tray();
            _ = Core.SystemState.Warm();
            return;
        }
        // With the icon on, closing the window keeps Kestrel by the clock; "Quit" in its menu ends it.
        if (Core.Care.AppPresence.TrayOn && Arg(args, "--shot") is null)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = new Tray();
        }

        if (double.TryParse(Arg(args, "--textscale"), out var ts)) TextScale.Override = ts;
        var shot = Arg(args, "--shot");
        // The logo card is drawn first; the main window is built right after it is on screen.
        var splash = shot is null ? new SplashWindow() : null;
        splash?.Show();
        // The splash covers the first check: the scans start now and the window opens with its figures
        // filled in, instead of a short logo flash followed by a second wait inside the window.
        var warm = Core.SystemState.Warm();
        Dispatcher.BeginInvoke(async () =>
        {
            if (splash is not null) await Task.WhenAny(warm, Task.Delay(TimeSpan.FromSeconds(6)));
            Core.Care.SelfHeal.Run();
            var main = new MainWindow(Arg(args, "--page"));
            MainWindow = main;
            if (shot is not null) Screenshot(main, shot);
            if (splash is not null) main.ContentRendered += (_, _) => splash.Finish();
            main.Show();
            // An update closes the card with the rest of Kestrel: bring it back (its own lock stops a second copy).
            if (shot is null && Core.Care.DesktopCardSetting.IsOn)
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppData.LaunchPath, "--card") { UseShellExecute = false }); }
                catch (System.ComponentModel.Win32Exception) { }
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    static void ShotOf(Window w, string file)
    {
        if (w.Content is not FrameworkElement root) return;
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth * 2), (int)(root.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x6b, 0x5a, 0x48)), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); // a desktop-like backdrop
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }
        bmp.Render(dv);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var fs = System.IO.File.Create(file);
        enc.Save(fs);
    }

    /// <summary>Brings the window up, building it the first time (after a start to the tray).</summary>
    public static void ShowMain()
    {
        var page = Core.PageRequest.Take();
        if (Current.MainWindow is Kestrel.MainWindow m) { if (page is not null) m.Navigate(page); m.BringToFront(); return; }
        var w = new Kestrel.MainWindow(page);
        Current.MainWindow = w;
        w.Show();
    }

    /// <summary>Asks a Kestrel that is already running to open a page. False when none can be reached.</summary>
    public static bool AskRunning(string page)
    {
        try
        {
            if (!EventWaitHandle.TryOpenExisting(InstanceName + ".Activate", out var ev)) return false;
            using (ev) { Core.PageRequest.Write(page); return ev.Set(); }
        }
        catch (UnauthorizedAccessException) { return false; } // it runs as admin: the normal start hands over
    }

    public static bool Quitting { get; private set; }

    public static void Quit()
    {
        Quitting = true;
        Tray.Current?.Dispose();
        Current.Shutdown();
    }

    static bool Acquire(Mutex m, TimeSpan wait)
    {
        try { return m.WaitOne(wait); }
        catch (AbandonedMutexException) { return true; } // the previous Kestrel was killed
    }

    static string? Arg(string[] args, string name) =>
        QaOnly.Contains(name) && Installed ? null : args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();

    /// <summary>Test switches. The no-prompt admin task passes any arguments through and any program on the PC
    /// can start it, so an installed Kestrel ignores these (--shot could write a file anywhere as admin).</summary>
    static readonly HashSet<string> QaOnly = ["--qa", "--shot", "--shot-size", "--shot-delay", "--textscale", "--theme", "--lang"];
    static bool Installed => Core.Care.AdminTask.IsSafeLocation(Environment.ProcessPath);

    protected override void OnExit(ExitEventArgs e)
    {
        try { _instance?.ReleaseMutex(); } catch (ApplicationException) { }
        base.OnExit(e);
    }

    /// <summary>Kestrel amber, tuned per theme so text on it and it on surfaces pass WCAG AA.</summary>
    public void ApplyPalette()
    {
        bool hc = SystemParameters.HighContrast;
        bool light = _forcedLight ?? IsLightTheme();
        // Kestrel's language: the bird's rufous back is the accent (kept apart from amber, which means "caution"),
        // and the surfaces are warm stone rather than stock grey. Both themes meet WCAG AA for text on accent.
        Color accent = hc ? SystemColors.HighlightColor : light ? Color.FromRgb(0xA4, 0x48, 0x1E) : Color.FromRgb(0xE3, 0x86, 0x52);
        if (!hc)
        {
            Color bg = light ? Color.FromRgb(0xDF, 0xD8, 0xCD) : Color.FromRgb(0x1C, 0x19, 0x17);
            Color layer = light ? Color.FromRgb(0xE6, 0xE0, 0xD6) : Color.FromRgb(0x26, 0x22, 0x1F);
            Color raised = light ? Color.FromRgb(0xEC, 0xE7, 0xDF) : Color.FromRgb(0x2E, 0x29, 0x25);
            Resources["SolidBackgroundFillColorBase"] = bg;
            Set("SolidBackgroundFillColorBaseBrush", bg);
            Set("ApplicationBackgroundBrush", bg);
            Set("SolidBackgroundFillColorTertiaryBrush", raised);
            Set("LayerFillColorDefaultBrush", Color.FromArgb(light ? (byte)0x80 : (byte)0x4D, layer.R, layer.G, layer.B));
            Set("CardBackgroundFillColorDefaultBrush", light ? Color.FromRgb(0xEA, 0xE4, 0xDB) : Color.FromRgb(0x27, 0x23, 0x20)); // opaque, so the contour lines stay between the cards
            if (light)
            {
                // Fluent's controls are pure white; on warm stone they glare. Same warmth, a step lighter than the cards.
                Set("ControlFillColorDefaultBrush", Color.FromRgb(0xF0, 0xEB, 0xE4));
                Set("ControlFillColorSecondaryBrush", Color.FromRgb(0xE8, 0xE2, 0xD9));
                Set("TextControlBackgroundFillColorDefaultBrush", Color.FromRgb(0xF0, 0xEB, 0xE4));
            }
            else foreach (var k in new[] { "ControlFillColorDefaultBrush", "ControlFillColorSecondaryBrush", "TextControlBackgroundFillColorDefaultBrush" }) Resources.Remove(k);
            Set("CardStrokeColorDefaultBrush", light ? Color.FromArgb(0x1A, 0x5A, 0x3A, 0x20) : Color.FromArgb(0x1F, 0xFF, 0xE8, 0xD0));
        }
        else foreach (var k in new[] { "SolidBackgroundFillColorBase", "SolidBackgroundFillColorBaseBrush", "ApplicationBackgroundBrush", "SolidBackgroundFillColorTertiaryBrush", "LayerFillColorDefaultBrush", "CardBackgroundFillColorDefaultBrush", "CardStrokeColorDefaultBrush", "ControlFillColorDefaultBrush", "ControlFillColorSecondaryBrush", "TextControlBackgroundFillColorDefaultBrush" })
            Resources.Remove(k);
        Set("Accent", accent);
        // Fluent's own controls (check boxes, sliders, progress, focus) follow Windows' accent colour; point them at
        // Kestrel's so a tick, a toggle and a button are one colour, whatever accent the user's Windows has.
        if (!hc)
        {
            foreach (var k in new[] { "AccentFillColorDefaultBrush", "AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "SystemAccentColorBrush" }) Set(k, accent);
            Set("AccentFillColorSecondaryBrush", Color.FromArgb(0xE6, accent.R, accent.G, accent.B));
            Set("AccentFillColorTertiaryBrush", Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
            // The colours Fluent's templates derive their accent brushes from (dark theme reads Light1-3, light theme Dark1-3).
            foreach (var k in new[] { "SystemAccentColor", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3",
                                      "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3" })
                Resources[k] = accent;
            // Check boxes read their own keys, not the accent brushes.
            Set("CheckBoxCheckBackgroundFillChecked", accent);
            Set("CheckBoxCheckBackgroundFillCheckedPointerOver", Color.FromArgb(0xE6, accent.R, accent.G, accent.B));
            Set("CheckBoxCheckBackgroundFillCheckedPressed", Color.FromArgb(0xCC, accent.R, accent.G, accent.B));
            foreach (var k in new[] { "CheckBoxCheckBackgroundStrokeChecked", "CheckBoxCheckBackgroundStrokeCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPressed" }) Set(k, accent);
            Set("TextOnAccentFillColorPrimaryBrush", light ? Colors.White : Color.FromRgb(0x1F, 0x0E, 0x05));
        }
        Set("AccentSoft", Color.FromArgb(0x33, accent.R, accent.G, accent.B));
        Set("Success", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0x0F, 0x7B, 0x45) : Color.FromRgb(0x4C, 0xC3, 0x8A));
        Set("Caution", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0x9A, 0x5B, 0x0B) : Color.FromRgb(0xF2, 0xA9, 0x3B));
        Set("Critical", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xFF, 0x7A, 0x6E));
        // Info: the kestrel's slate blue-grey head rather than a stock blue.
        Set("Info", hc ? SystemColors.WindowTextColor : light ? Color.FromRgb(0x3E, 0x5A, 0x7E) : Color.FromRgb(0x96, 0xB2, 0xD4));
        Resources["OnAccent"] = new SolidColorBrush(hc ? SystemColors.HighlightTextColor : light ? Colors.White : Color.FromRgb(0x1F, 0x0E, 0x05));
    }

    bool? _forcedLight;

    /// <summary>system | light | dark, applied live: Fluent's own brushes and Kestrel's amber both switch.</summary>
    public void SetTheme(string theme)
    {
        _forcedLight = theme switch { "light" => true, "dark" => false, _ => null };
        ThemeMode = theme switch { "light" => ThemeMode.Light, "dark" => ThemeMode.Dark, _ => ThemeMode.System };
        ApplyPalette();
    }

    void Set(string key, Color c) => Resources[key] = new SolidColorBrush(c);

    static bool IsLightTheme()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is int v && v == 1;
    }
}

/// <summary>Windows' "Text size" setting (Settings › Accessibility). WPF ignores it by default, so
/// Kestrel scales its content to match (ISO 9241-171, WCAG 1.4.4).</summary>
public static class TextScale
{
    public static double? Override { get; set; }

    public static double Factor
    {
        get
        {
            if (Override is { } o) return Math.Clamp(o, 1, 2.25);
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            return k?.GetValue("TextScaleFactor") is int v ? Math.Clamp(v / 100.0, 1, 2.25) : 1;
        }
    }
}
