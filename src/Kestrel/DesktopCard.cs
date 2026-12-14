using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.Memory;

namespace Kestrel;

/// <summary>A small card on the desktop: memory now, last boot, free space. Its own light process (--card),
/// so it doesn't keep the main window's memory around. Clicking it opens Kestrel.</summary>
public sealed class DesktopCard : Window
{
    readonly TextBlock _mem = Line(22, FontWeights.SemiBold), _memNote = Line(12), _boot = Line(13), _disk = Line(13);
    readonly ProgressBar _bar = new() { Maximum = 1, Height = 4, Margin = new(0, 6, 0, 8), Focusable = false };
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    static Mutex? _single;

    public static void Run(Application app)
    {
        _single = new Mutex(true, "Kestrel.Card." + Environment.UserName, out bool first);
        if (!first) { app.Shutdown(); return; }
        var close = new EventWaitHandle(false, EventResetMode.AutoReset, DesktopCardSetting.CloseEventName);
        var card = new DesktopCard();
        new Thread(() => { close.WaitOne(); app.Dispatcher.BeginInvoke(app.Shutdown); }) { IsBackground = true }.Start();
        app.MainWindow = card;
        card.Show();
    }

    static TextBlock Line(double size, FontWeight? w = null)
    {
        var t = new TextBlock { FontSize = size, FontWeight = w ?? FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, size >= 20 ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
        return t;
    }

    DesktopCard()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Width = 220; SizeToContent = SizeToContent.Height;
        Title = Loc.T("Kestrel card", "Kestrel kartı");

        var title = new TextBlock { Text = Loc.T("Memory", "Bellek"), FontSize = 12 };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        var hide = new Button { Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Padding = new(6, 2, 6, 2),
            Background = Brushes.Transparent, BorderThickness = new(0), ToolTip = Loc.T("Hide until next sign-in", "Sonraki oturuma kadar gizle") };
        System.Windows.Automation.AutomationProperties.SetName(hide, (string)hide.ToolTip);
        hide.Click += (_, _) => Close();
        var head = new DockPanel();
        DockPanel.SetDock(hide, Dock.Right);
        head.Children.Add(hide);
        head.Children.Add(title);

        var stack = new StackPanel { Children = { head, _mem, _bar, _memNote, _boot, _disk } };
        var border = new Border { CornerRadius = new(12), Padding = new(14, 10, 10, 12), Margin = new(8), Child = stack, BorderThickness = new(1), Cursor = Cursors.Hand,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.2 } };
        border.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        Content = border;
        _boot.Margin = new(0, 6, 0, 0);

        // Drag to move; a click without moving opens Kestrel.
        Point down = default;
        border.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); DragMove(); };
        border.MouseLeftButtonUp += (_, e) => { if ((e.GetPosition(this) - down).Length < 3) OpenKestrel(); SavePlace(); };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) OpenKestrel(); };

        LoadPlace();
        _timer.Tick += (_, _) => Refresh();
        Loaded += async (_, _) =>
        {
            Refresh();
            _timer.Start();
            var r = await Task.Run(() => Core.Boot.BootHistory.Read(10));
            _boot.Text = r.LastMeasured is { } b ? Loc.T($"Last boot {Format.Seconds(b.TotalMs)}", $"Son açılış {Format.Seconds(b.TotalMs)}") : "";
        };
    }

    void Refresh()
    {
        var m = MemoryInfo.Read();
        _mem.Text = Loc.T($"{m.UsedFraction * 100:0}% in use", $"%{m.UsedFraction * 100:0} kullanımda");
        _bar.Value = m.UsedFraction;
        _bar.SetResourceReference(ForegroundProperty, m.Pressure switch { MemoryPressure.Tight => "Critical", MemoryPressure.Busy => "Caution", _ => "Success" });
        _memNote.Text = m.Pressure switch
        {
            MemoryPressure.Tight => Loc.T("Tight — click to see who uses it", "Sıkışık — kimin kullandığını görmek için tıkla"),
            MemoryPressure.Busy => Loc.T($"Busy · {Format.Bytes((long)m.Available)} available", $"Yoğun · {Format.Bytes((long)m.Available)} kullanılabilir"),
            _ => Loc.T($"Fine · {Format.Bytes((long)m.Available)} available", $"Rahat · {Format.Bytes((long)m.Available)} kullanılabilir"),
        };
        var (free, size) = SystemState.SystemDrive();
        _disk.Text = size > 0 ? Loc.T($"{Format.Bytes(free)} free on {Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\')}", $"{Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\')} sürücüsünde {Format.Bytes(free)} boş") : "";
        System.Windows.Automation.AutomationProperties.SetName(this, string.Join(". ", new[] { _mem.Text, _memNote.Text, _boot.Text, _disk.Text }.Where(x => x.Length > 0)));
    }

    void OpenKestrel()
    {
        var page = MemoryInfo.Read().Pressure == MemoryPressure.Relaxed ? "overview" : "memory";
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--page {page}") { UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    static string PlaceFile => AppData.File("card.txt");

    void LoadPlace()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - Width - 16; Top = wa.Top + 16;
        try
        {
            var p = File.ReadAllText(PlaceFile).Split(',');
            if (p.Length == 2 && double.TryParse(p[0], System.Globalization.CultureInfo.InvariantCulture, out var l) && double.TryParse(p[1], System.Globalization.CultureInfo.InvariantCulture, out var t)
                && l >= SystemParameters.VirtualScreenLeft && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 40
                && t >= SystemParameters.VirtualScreenTop && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40)
            { Left = l; Top = t; }
        }
        catch (IOException) { }
    }

    void SavePlace()
    {
        try { File.WriteAllText(PlaceFile, FormattableString.Invariant($"{Left},{Top}")); } catch (IOException) { }
    }
}
