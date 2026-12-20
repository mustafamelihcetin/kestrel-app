using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Kestrel.Core;
using Kestrel.Pages;

namespace Kestrel;

/// <summary>A page knows how to refresh itself and how to lay itself out for the window width.</summary>
/// <summary>A page whose F5 means "check again", not just "shown".</summary>
public interface IRefreshable { void Reload(); }

public interface IPage
{
    void OnShown();
    void SetLayout(WidthClass width);
}

public enum WidthClass { Narrow, Medium, Wide }

public sealed class NavEntry(string key, string glyph, string label, Func<UserControl> make) : INotifyPropertyChanged
{
    public string Key { get; } = key;
    public string Glyph { get; } = glyph;
    public string Label { get; } = label;
    public Func<UserControl> Make { get; } = make;
    public UserControl? Page { get; set; }

    // The rail is also a dashboard: each section's state in a word, a dot when it wants a look.
    string _status = "";
    public string Status { get => _status; set { _status = value; Changed(); } }
    bool _alert;
    public bool Alert { get => _alert; set { _alert = value; Changed(); Changed(nameof(AlertVisibility)); } }
    public Visibility AlertVisibility => _alert ? Visibility.Visible : Visibility.Collapsed;

    Visibility _labelVisibility = Visibility.Visible;
    public Visibility LabelVisibility { get => _labelVisibility; set { _labelVisibility = value; Changed(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    public override string ToString() => Label; // what screen readers announce
}

public partial class MainWindow : Window
{
    readonly List<NavEntry> _entries;
    WidthClass _width = WidthClass.Wide;

    public static MainWindow? Current { get; private set; }

    public MainWindow(string? startPage = null)
    {
        InitializeComponent();
        Loaded += (_, _) => Breathe();
        Current = this;
        _entries = Pages.Registry.All();
        Nav.ItemsSource = _entries;
        AutomationProperties.SetName(Nav, Loc.T("Sections", "Bölümler"));

        AdminLabel.Text = Elevation.IsAdmin ? Loc.T("Running as admin", "Yönetici olarak çalışıyor") : Loc.T("More with admin rights", "Yönetici izniyle daha fazlası");
        AdminButton.IsEnabled = !Elevation.IsAdmin;
        // Already admin (the usual case since installs open without a prompt): nothing to do, so no box.
        AdminButton.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        AdminButton.ToolTip = Elevation.IsAdmin
            ? Loc.T("Kestrel can change machine-wide settings.", "Kestrel tüm bilgisayarı etkileyen ayarları değiştirebilir.")
            : Loc.T("Restart Kestrel as administrator to change settings that affect every user.", "Tüm kullanıcıları etkileyen ayarları değiştirmek için Kestrel'i yönetici olarak yeniden aç.");
        AutomationProperties.SetName(AdminButton, AdminLabel.Text);
        InitFind();
        _railPref = LoadRailPref();
        WindowPlacement.Restore(this);
        Closing += (_, e) =>
        {
            WindowPlacement.Save(this);
            // The icon by the clock keeps Kestrel ready: closing hides the window instead of quitting.
            if (Tray.Current is not null && !App.Quitting) { e.Cancel = true; Hide(); }
        };
        // A maximised window with custom chrome reaches past the screen edge by the frame width.
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized
            ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + SystemParameters.FixedFrameVerticalBorderWidth,
                            SystemParameters.WindowResizeBorderThickness.Top + SystemParameters.FixedFrameHorizontalBorderHeight - 1,
                            SystemParameters.WindowResizeBorderThickness.Right + SystemParameters.FixedFrameVerticalBorderWidth,
                            SystemParameters.WindowResizeBorderThickness.Bottom + SystemParameters.FixedFrameHorizontalBorderHeight)
            : new Thickness(0);

        CommandBindings.Add(new CommandBinding(NavigationCommands.Refresh, (_, _) => { if (Host.Content is IRefreshable r) r.Reload(); else (Host.Content as IPage)?.OnShown(); }));
        // Ctrl+1..9 jump to a section.
        for (int i = 0; i < Math.Min(9, _entries.Count); i++)
        {
            int idx = i;
            var cmd = new RoutedCommand();
            CommandBindings.Add(new CommandBinding(cmd, (_, _) => Nav.SelectedIndex = idx));
            InputBindings.Add(new KeyBinding(cmd, Key.D1 + i, ModifierKeys.Control));
        }

        ApplyTextScale();
        Pages.OverviewPage.ScoreChanged += score => Dispatcher.BeginInvoke(() =>
        {
            var o = _entries.First(x => x.Key == "overview");
            o.Status = score.ToString(); o.Alert = score < 60;
            MiniRing.Target = score; MiniRing.Value = score;
            RailLabel.Text = Loc.T("Health score", "Sağlık puanı");
            RailVerdict.Text = score >= 90 ? Loc.T("Excellent", "Çok iyi") : score >= 75 ? Loc.T("Good", "İyi") : score >= 55 ? Loc.T("Time for care", "Bakım zamanı") : Loc.T("Needs attention", "İlgi istiyor");
            _scored = true; ApplyRailCard();
        });
        Core.History.Journal.Shared.Changed += () => Dispatcher.BeginInvoke(() => _ = RefreshRail());
        var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        tick.Tick += (_, _) => UpdateMemoryStatus();
        tick.Start();
        var fresh = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        fresh.Tick += async (_, _) => { if (!IsVisible) return; await Task.WhenAll(SystemState.Startup(refresh: true), SystemState.Reclaimable(refresh: true)); await RefreshRail(); };
        fresh.Start();
        _ = RefreshRail();
        if (startPage is not null) Navigate(startPage);
        if (Nav.SelectedIndex < 0) Nav.SelectedIndex = 0;
    }

    double _scale = 1;

    /// <summary>Follows Windows' text size: the whole content scales, and the layout breakpoints
    /// use the scaled width so a large text size gets the compact layout it needs.</summary>
    public void ApplyTextScale()
    {
        _scale = TextScale.Factor;
        if (Content is FrameworkElement root)
            root.LayoutTransform = _scale > 1.001 ? new System.Windows.Media.ScaleTransform(_scale, _scale) : null;
        _width = (WidthClass)(-1);
        OnSizeChanged(this, null);
    }

    NavEntry E(string key) => _entries.First(x => x.Key == key);

    void UpdateMemoryStatus()
    {
        var m = Core.Memory.MemoryInfo.Read();
        if (m.Total == 0) return;
        E("memory").Status = Loc.T($"{m.UsedFraction * 100:0}%", $"%{m.UsedFraction * 100:0}");
        E("memory").Alert = m.Pressure == Core.Memory.MemoryPressure.Tight;
    }

    /// <summary>Fills the rail's status words from the shared scans; never blocks the window.</summary>
    async Task RefreshRail()
    {
        try
        {
            UpdateMemoryStatus();
            var startup = await SystemState.Startup();
            int on = SystemState.AppsOn(startup);
            int gone = startup.Count(SystemState.IsBroken);
            E("startup").Status = Loc.T($"{on} on", $"{on} açık");
            E("startup").Alert = gone > 0;
            long reclaim = await SystemState.Reclaimable();
            E("cleanup").Status = Format.Bytes(reclaim);
            E("cleanup").Alert = reclaim > 5L * 1024 * 1024 * 1024;
            RailClean.Content = Loc.T($"Clean {Format.Bytes(reclaim)}", $"{Format.Bytes(reclaim)} temizle");
            RailClean.Visibility = reclaim > 100L * 1024 * 1024 ? Visibility.Visible : Visibility.Collapsed;
            int apps = (await SystemState.InstalledApps()).Count;
            E("apps").Status = apps.ToString();
            int undoable = Core.History.Journal.Shared.Records.Where(r => r.CanUndo && !r.Undone).Select(r => r.Group).Distinct().Count();
            var mem = Core.Memory.MemoryInfo.Read();
            var facts = new List<(string text, string tone, string page)>();
            if (reclaim > 1L << 30) facts.Add((Loc.T($"{Format.Bytes(reclaim)} of junk files", $"{Format.Bytes(reclaim)} gereksiz dosya"), reclaim > 5L << 30 ? "Caution" : "TextFillColorSecondaryBrush", "cleanup"));
            if (gone > 0) facts.Add((Loc.T($"{gone} broken startup entries", $"{gone} kırık başlangıç kaydı"), "Caution", "startup"));
            if (on > 8) facts.Add((Loc.T($"{on} programs start with Windows", $"{on} program Windows'la açılıyor"), "TextFillColorSecondaryBrush", "startup"));
            if (mem.Pressure == Core.Memory.MemoryPressure.Tight) facts.Add((Loc.T("Memory is tight", "Bellek sıkışık"), "Critical", "memory"));
            if (facts.Count == 0) facts.Add((Loc.T("Nothing needs doing", "Yapılacak bir şey yok"), "Success", "overview"));
            RailFacts.Children.Clear();
            foreach (var (text, tone, page) in facts.Take(3)) RailFacts.Children.Add(Fact(text, tone, page));
            E("tweaks").Status = undoable > 0 ? Loc.T($"{undoable} undoable", $"{undoable} değişiklik") : "";
            // The rail card's score comes from the overview check; run it in the background if that page hasn't been opened.
            if (!_scored) { var o = E("overview"); o.Page ??= o.Make(); if (o.Page is IPage ip && Host.Content != o.Page) ip.OnShown(); }

        }
        catch (Exception ex) { ErrorLog.Write(ex, "Rail status"); }
    }

    public void BringToFront()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true; Topmost = false;
        Focus();
    }

    bool _scored, _railOpen = true;
    // Not on Overview: the hero already shows the score and the one action, and a second copy beside it split the eye
    // between two identical scores and two filled buttons.
    // The rail is a 76 px icon rail now; the health card lives on Overview only.
    void ApplyRailCard() => RailCard.Visibility = Visibility.Collapsed;
    void OnRailClean(object sender, RoutedEventArgs e) => Navigate("cleanup");

    /// <summary>One finding in the rail card: a coloured dot and a short line; clicking opens the page that fixes it.</summary>
    Button Fact(string text, string tone, string page)
    {
        var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Margin = new(1, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, tone);
        var label = new TextBlock { Text = text, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        var b = new Button { Content = new DockPanel { Children = { dot, label } }, Margin = new(-6, 0, -6, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, ToolTip = text };
        b.SetResourceReference(StyleProperty, "RowButton");
        AutomationProperties.SetName(b, text);
        b.Click += (_, _) => Navigate(page);
        return b;
    }

    public void Navigate(string key)
    {
        // A key may name a tab inside a section ("disk" lives in Cleanup).
        int i = _entries.FindIndex(e => e.Key == key);
        if (i < 0) i = _entries.FindIndex(e => (e.Page ??= e.Make()) is Pages.Section s && s.Has(key));
        if (i < 0) return;
        _pendingTab = key;
        if (Nav.SelectedIndex == i) Open(_entries[i]); else Nav.SelectedIndex = i;
    }

    string? _pendingTab;

    void Open(NavEntry entry)
    {
        entry.Page ??= entry.Make();
        Host.Content = entry.Page;
        Title = $"{entry.Label} – {Kestrel.Core.AppId.Name}";
        if (entry.Page is IPage p) p.SetLayout(_width);
        if (entry.Page is Pages.Section s) { s.Select(_pendingTab ?? s.Current); s.Enter(); }
        else (entry.Page as IPage)?.OnShown();
        _pendingTab = null;
    }

    void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is NavEntry entry) Open(entry);
        ApplyRailCard();
    }

    void OnSizeChanged(object sender, SizeChangedEventArgs? e)
    {
        if (RailCard is not null) ApplyRailCard();
        if (FindHost is not null) ApplyFindWidth(ActualWidth);
        double width = ActualWidth / _scale;
        var w = width >= 1280 ? WidthClass.Wide : width >= 800 ? WidthClass.Medium : WidthClass.Narrow;
        if (w == _width) return;
        _width = w;
        ApplyRail();
        (Host.Content as IPage)?.SetLayout(w);
    }

    // The rail opens by itself on wide windows; the ☰ button overrides that and is remembered.
    bool? _railPref;

    void ApplyRail()
    {
        // An 84 px labelled rail on medium and wide windows; on narrow ones it hides behind the ☰ button.
        bool open = _width != WidthClass.Narrow || _railOpenNarrow;
        RailColumn.Width = new GridLength(open ? 84 : 0);
        bool narrow = _width == WidthClass.Narrow;
        RailToggle.Visibility = narrow ? Visibility.Visible : Visibility.Collapsed;
        // The logo sits on the rail's centre line, right above the section icons (title bar starts 6 px in).
        BrandIcon.Margin = new Thickness(narrow ? 8 : 42 - 6 - BrandIcon.Width / 2, 0, 0, 0);

        _railOpen = open; ApplyRailCard();
        foreach (var entry in _entries) entry.LabelVisibility = open ? Visibility.Visible : Visibility.Collapsed;
        var label = open ? Loc.T("Collapse menu", "Menüyü daralt") : Loc.T("Expand menu", "Menüyü genişlet");
        RailToggle.ToolTip = label; System.Windows.Automation.AutomationProperties.SetName(RailToggle, label);
        AutomationProperties.SetName(RailToggle, label);
    }

    bool _railOpenNarrow;

    void OnRailToggle(object sender, RoutedEventArgs e)
    {
        _railOpenNarrow = RailColumn.Width.Value < 1; // only narrow windows have the toggle
        ApplyRail();
    }

    static bool? LoadRailPref()
    {
        try { var f = AppData.File("rail.txt"); return File.Exists(f) ? File.ReadAllText(f).Trim() == "open" : null; }
        catch (IOException) { return null; }
    }

    static void SaveRailPref(bool open)
    {
        try { File.WriteAllText(AppData.File("rail.txt"), open ? "open" : "closed"); } catch (IOException) { }
    }

    void OnRestartAdmin(object sender, RoutedEventArgs e) => RestartAsAdmin();

    public void RestartAsAdmin()
    {
        var entry = Nav.SelectedItem as NavEntry;
        var key = entry?.Page is Pages.Section sec ? sec.Current : entry?.Key ?? "";
        // With "open as admin without asking" set up, no UAC prompt; otherwise the usual one.
        if (Core.Care.AdminTask.TryRun($"--page {key}") || Elevation.RestartElevated($"--page {key}")) Application.Current.Shutdown();
    }

    /// <summary>The contour map drifts very slowly (a few degrees and 4% over 40 s, back and forth), so the window
    /// feels alive without anything moving fast enough to catch the eye. Still when motion is turned off.</summary>
    void Breathe()
    {
        var turn = new System.Windows.Media.RotateTransform();
        var grow = new System.Windows.Media.ScaleTransform();
        Terrain.RenderTransform = new System.Windows.Media.TransformGroup { Children = { grow, turn } };
        Terrain.CacheMode = new System.Windows.Media.BitmapCache(1.5); // drawn once; each frame only moves the bitmap
        bool light = Application.Current.Resources["OnAccent"] is System.Windows.Media.SolidColorBrush b && b.Color == System.Windows.Media.Colors.White;
        Terrain.Opacity = light ? 0.16 : 0.24;
        if (!Kestrel.Controls.Motion.On) return;
        var ease = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut };
        System.Windows.Media.Animation.DoubleAnimation A(double to) => new(0, to, TimeSpan.FromSeconds(40))
            { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = ease };
        turn.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, A(-4));
        var g = new System.Windows.Media.Animation.DoubleAnimation(1, 1.04, TimeSpan.FromSeconds(40)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = ease };
        grow.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, g);
        grow.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, g);
    }
}
