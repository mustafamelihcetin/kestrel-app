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
        Current = this;
        _entries = Pages.Registry.All();
        Nav.ItemsSource = _entries;
        AutomationProperties.SetName(Nav, Loc.T("Sections", "Bölümler"));

        AdminLabel.Text = Elevation.IsAdmin ? Loc.T("Running as admin", "Yönetici olarak çalışıyor") : Loc.T("Restart as admin", "Yönetici olarak aç");
        AdminButton.IsEnabled = !Elevation.IsAdmin;
        // Already admin (the usual case since installs open without a prompt): nothing to do, so no box.
        AdminButton.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        AdminButton.ToolTip = Elevation.IsAdmin
            ? Loc.T("Kestrel can change machine-wide settings.", "Kestrel tüm bilgisayarı etkileyen ayarları değiştirebilir.")
            : Loc.T("Restart Kestrel as administrator to change settings that affect every user.", "Tüm kullanıcıları etkileyen ayarları değiştirmek için Kestrel'i yönetici olarak yeniden aç.");
        AutomationProperties.SetName(AdminButton, AdminLabel.Text);
        _railPref = LoadRailPref();
        WindowPlacement.Restore(this);
        Closing += (_, _) => WindowPlacement.Save(this);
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
        int start = _entries.FindIndex(e => e.Key == startPage);
        Nav.SelectedIndex = start >= 0 ? start : 0;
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

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true; Topmost = false;
        Focus();
    }

    public void Navigate(string key)
    {
        int i = _entries.FindIndex(e => e.Key == key);
        if (i >= 0) Nav.SelectedIndex = i;
    }

    void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not NavEntry entry) return;
        entry.Page ??= entry.Make();
        Host.Content = entry.Page;
        Title = $"{entry.Label} – Kestrel";
        if (entry.Page is IPage p) { p.SetLayout(_width); p.OnShown(); }
    }

    void OnSizeChanged(object sender, SizeChangedEventArgs? e)
    {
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
        bool open = _width == WidthClass.Narrow ? _railOpenNarrow : _railPref ?? _width == WidthClass.Wide;
        RailColumn.Width = new GridLength(open ? 220 : 56);
        AdminLabel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        foreach (var entry in _entries) entry.LabelVisibility = open ? Visibility.Visible : Visibility.Collapsed;
        var label = open ? Loc.T("Collapse menu", "Menüyü daralt") : Loc.T("Expand menu", "Menüyü genişlet");
        RailToggle.ToolTip = label; System.Windows.Automation.AutomationProperties.SetName(RailToggle, label);
        AutomationProperties.SetName(RailToggle, label);
    }

    bool _railOpenNarrow;

    void OnRailToggle(object sender, RoutedEventArgs e)
    {
        bool open = RailColumn.Width.Value > 100;
        if (_width == WidthClass.Narrow) _railOpenNarrow = !open; // temporary on small windows
        else { _railPref = !open; SaveRailPref(_railPref.Value); }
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
        var key = (Nav.SelectedItem as NavEntry)?.Key ?? "";
        // With "open as admin without asking" set up, no UAC prompt; otherwise the usual one.
        if (Core.Care.AdminTask.TryRun($"--page {key}") || Elevation.RestartElevated($"--page {key}")) Application.Current.Shutdown();
    }
}
