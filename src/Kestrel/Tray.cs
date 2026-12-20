using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;

namespace Kestrel;

/// <summary>Kestrel's icon by the clock. Left click opens the window; right click opens a menu drawn in Kestrel's
/// own style (Windows' plain menu would look foreign next to the rest): the state in one line, the few things
/// worth doing from here, starting with Windows, and quitting.</summary>
public sealed class Tray : IDisposable
{
    readonly System.Windows.Forms.NotifyIcon _icon;
    TrayMenu? _menu;

    public static Tray? Current { get; private set; }

    public Tray()
    {
        Current = this;
        _icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = Kestrel.Core.AppId.Name,
            Visible = true,
        };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left) Application.Current.Dispatcher.Invoke(App.ShowMain);
            else if (e.Button == System.Windows.Forms.MouseButtons.Right) Application.Current.Dispatcher.Invoke(OpenMenu);
        };
    }

    void OpenMenu()
    {
        _menu?.Close();
        _menu = new TrayMenu();
        _menu.Show();
        _menu.Activate();
    }

    public void Notify(string text) => _icon.ShowBalloonTip(4000, Kestrel.Core.AppId.Name, text, System.Windows.Forms.ToolTipIcon.None);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        Current = null;
    }
}

/// <summary>The tray's right-click card. Opens just above the cursor, closes when it loses focus.</summary>
sealed class TrayMenu : Window
{
    bool _closing;

    public TrayMenu()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        Deactivated += (_, _) => { if (!_closing) Close(); };
        Closing += (_, _) => _closing = true;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var stack = new StackPanel { MinWidth = 200, Margin = new Thickness(4) };

        // Header: the logo, the name, the state in one line.
        var head = new DockPanel { Margin = new Thickness(10, 8, 12, 8) };
        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/kestrel.png")), Width = 24, Height = 24 };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        head.Children.Add(logo);
        var names = new StackPanel { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        names.Children.Add(Text(Kestrel.Core.AppId.Name, 13, FontWeights.SemiBold, "TextFillColorPrimaryBrush"));
        var mem = Core.Memory.MemoryInfo.Read();
        var state = Text(Loc.T($"Memory {mem.UsedFraction * 100:0}% · checking…", $"Bellek %{mem.UsedFraction * 100:0} · bakılıyor…"), 12, FontWeights.Normal, "TextFillColorSecondaryBrush");
        names.Children.Add(state);
        head.Children.Add(names);
        stack.Children.Add(head);
        _ = FillState(state, mem);

        stack.Children.Add(Divider());
        stack.Children.Add(Item("", Loc.T("Open Kestrel", "Kestrel'i aç"), () => App.ShowMain()));
        var quick = Item("", Loc.T("Quick clean", "Hızlı temizlik"), QuickClean);
        stack.Children.Add(quick);
        _ = FillQuick(quick);
        stack.Children.Add(Item("", Loc.T("Memory", "Bellek"), () => { App.ShowMain(); MainWindow.Current?.Navigate("memory"); }));
        stack.Children.Add(Item("", Loc.T("Startup", "Başlangıç"), () => { App.ShowMain(); MainWindow.Current?.Navigate("startup"); }));
        stack.Children.Add(Divider());

        // Switches right in the menu: no trip to Settings for the two things people flip from here.
        stack.Children.Add(SwitchRow("\uE7E8", Loc.T("Start with Windows", "Windows açılınca başlat"), () => AppPresence.StartsWithWindows,
            on => AppPresence.SetStartsWithWindows(on, AppData.LaunchPath)));
        stack.Children.Add(SwitchRow("\uE7F4", Loc.T("Desktop card", "Masaüstü kartı"), () => DesktopCardSetting.IsOn, on =>
        {
            try { DesktopCardSetting.Turn(on, AppData.LaunchPath); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.IO.IOException) { }
        }));
        stack.Children.Add(Divider());
        stack.Children.Add(Item("\uE8BB", Loc.T("Quit Kestrel", "Kestrel'den çık"), App.Quit));

        var card = new Border
        {
            CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = stack, Margin = new Thickness(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 6, Opacity = 0.35 },
        };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        Content = card;

        // Just above the cursor, kept on the screen it is on.
        Loaded += (_, _) =>
        {
            var p = System.Windows.Forms.Control.MousePosition;
            var src = PresentationSource.FromVisual(this);
            double sx = src?.CompositionTarget?.TransformFromDevice.M11 ?? 1, sy = src?.CompositionTarget?.TransformFromDevice.M22 ?? 1;
            var wa = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
            Left = Math.Min(p.X * sx - ActualWidth + 16, wa.Right * sx - ActualWidth);
            Top = Math.Max(wa.Top * sy, Math.Min(p.Y * sy - ActualHeight + 16, wa.Bottom * sy - ActualHeight));
            if (Motion.On)
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
            }
        };
    }

    static async Task FillState(TextBlock t, Core.Memory.MemorySnapshot mem)
    {
        try
        {
            var startup = await SystemState.Startup();
            t.Text = Loc.T($"Memory {mem.UsedFraction * 100:0}% · {SystemState.AppsOn(startup)} at startup", $"Bellek %{mem.UsedFraction * 100:0} · başlangıçta {SystemState.AppsOn(startup)}");
        }
        catch { }
    }

    static async Task FillQuick(Button b)
    {
        try
        {
            long bytes = await SystemState.Reclaimable();
            if (b.Content is DockPanel d && d.Children.OfType<TextBlock>().FirstOrDefault(t => t.Tag as string == "size") is { } size) size.Text = Format.Bytes(bytes);
        }
        catch { }
    }

    void QuickClean()
    {
        _ = Task.Run(() =>
        {
            var r = Core.Care.Maintenance.Run(Core.History.Journal.Shared, Loc.T("Quick clean", "Hızlı temizlik"));
            SystemState.Reclaimable(refresh: true);
            Application.Current.Dispatcher.Invoke(() => Tray.Current?.Notify(Loc.T($"Freed {Format.Bytes(r.FreedBytes)}.", $"{Format.Bytes(r.FreedBytes)} yer açıldı.")));
        });
    }

    static TextBlock Text(string s, double size, FontWeight weight, string brush)
    {
        var t = new TextBlock { Text = s, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }

    static DockPanel SwitchRow(string glyph, string label, Func<bool> read, Action<bool> set)
    {
        var row = new DockPanel { Margin = new Thickness(10, 4, 14, 4) };
        var icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 14, Width = 30, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        var sw = new Kestrel.Controls.Switch { IsChecked = read(), Width = 46, Margin = new Thickness(16, 0, 0, 0) };
        sw.ToggleRequested += (_, _) => { set(sw.IsChecked != true); sw.IsChecked = read(); };
        System.Windows.Automation.AutomationProperties.SetName(sw, label);
        DockPanel.SetDock(sw, Dock.Right);
        row.Children.Add(sw);
        row.Children.Add(Text(label, 13, FontWeights.Normal, "TextFillColorPrimaryBrush"));
        return row;
    }

    static Border Divider()
    {
        var b = new Border { Height = 1, Margin = new Thickness(4, 3, 4, 3) };
        b.SetResourceReference(Border.BackgroundProperty, "DividerStrokeColorDefaultBrush");
        return b;
    }

    Button Item(string glyph, string label, Action act)
    {
        var d = new DockPanel();
        var icon = new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 14, Width = 30, VerticalAlignment = VerticalAlignment.Center };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        d.Children.Add(icon);
        // Right: a quiet figure (the size for Quick clean); the label fills the rest.
        var size = Text("", 12, FontWeights.Normal, "TextFillColorSecondaryBrush");
        size.Tag = "size";
        size.Margin = new Thickness(24, 0, 0, 0);
        DockPanel.SetDock(size, Dock.Right);
        d.Children.Add(size);
        d.Children.Add(Text(label, 13, FontWeights.Normal, "TextFillColorPrimaryBrush"));
        var b = new Button
        {
            Content = d, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(10, 7, 14, 7),
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(0),
        };
        System.Windows.Automation.AutomationProperties.SetName(b, label);
        b.Click += (_, _) => { if (!_closing) Close(); act(); };
        return b;
    }
}
