using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Kestrel.Pages;

/// <summary>One rail entry holding related pages as tabs ("Cleanup": files, disk map, registry).
/// Fewer places to look, nothing removed: every page keeps working as before, made on first use.</summary>
public sealed class Section : UserControl, IPage, IRefreshable
{
    public sealed record Tab(string Key, string Label, Func<UserControl> Make);

    readonly List<Tab> _tabs;
    readonly Dictionary<string, UserControl> _made = [];
    readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, Margin = new(30, 18, 40, 0) };
    // The section's name in the display face above its tabs: every page opens with the same serif voice as Overview.
    readonly TextBlock _title = new() { Margin = new(40, 22, 40, 0) };
    readonly ContentControl _host = new() { Focusable = false, RenderTransform = new System.Windows.Media.TranslateTransform() };
    readonly Grid _column = new();
    WidthClass _width = WidthClass.Wide;

    public string Current { get; private set; }
    public IReadOnlyList<Tab> Tabs => _tabs;

    public Section(string title, params Tab[] tabs)
    {
        _tabs = [.. tabs];
        Current = _tabs[0].Key;
        // One centred column for the tabs and the page, so every page starts on the same line at every width.
        var grid = _column;
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        if (_tabs.Count > 1)
        {
            System.Windows.Automation.AutomationProperties.SetName(_strip, title);
            foreach (var t in _tabs)
            {
                var b = new RadioButton { Content = t.Label, Tag = t.Key, GroupName = "tabs-" + title, Style = (Style)Application.Current.FindResource("TabPill") };
                b.Checked += (_, _) => Show(t.Key);
                _strip.Children.Add(b);
            }
            _title.Text = title;
            _title.Style = (Style)Application.Current.FindResource("PageHeader");
            _strip.Margin = new(30, 6, 40, 0);
            grid.Children.Add(new StackPanel { Children = { _title, _strip } });
        }
        Grid.SetRow(_host, 1);
        grid.Children.Add(_host);
        Content = grid;
        ApplyPadding();
    }

    public bool Has(string key) => _tabs.Any(t => t.Key == key);

    /// <summary>Opens a tab by key; an unknown key opens the first.</summary>
    public void Select(string key)
    {
        if (!Has(key)) key = _tabs[0].Key;
        var pill = _strip.Children.OfType<RadioButton>().FirstOrDefault(r => (string)r.Tag == key);
        if (pill is not null && pill.IsChecked != true) { pill.IsChecked = true; return; } // Checked calls Show
        Show(key);
    }

    void Show(string key)
    {
        var tab = _tabs.First(t => t.Key == key);
        if (!_made.TryGetValue(key, out var page))
        {
            page = tab.Make();
            // The tab already names the page: its own big title would say it twice.
            if (_tabs.Count > 1 && page.FindName("Header") is FrameworkElement h) h.Visibility = Visibility.Collapsed;
            _made[key] = page;
        }
        bool changed = !ReferenceEquals(_host.Content, page);
        Current = key;
        _host.Content = page;
        if (changed) Enter();
        if (page is IPage p) { p.SetLayout(_width); p.OnShown(); }
        if (Window.GetWindow(this) is { } w) w.Title = $"{tab.Label} – {Kestrel.Core.AppId.Name}";
    }

    /// <summary>The page settles in: a short fade and an 8-pixel rise, so a switch feels like a glide, not a jump.</summary>
    public void Enter()
    {
        if (!Kestrel.Controls.Motion.On) return;
        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        var d = TimeSpan.FromMilliseconds(220);
        _host.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, d) { EasingFunction = ease });
        ((System.Windows.Media.TranslateTransform)_host.RenderTransform).BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
            new System.Windows.Media.Animation.DoubleAnimation(8, 0, d) { EasingFunction = ease });
    }

    void ApplyPadding()
    {
        // The side margin lives inside each page's scroll area (PagePad), so the scroll bar sits on the window's
        // edge and the content keeps the same space on both sides. The tabs start on the same line.
        double side = _width == WidthClass.Narrow ? 20 : 40;
        Resources["PagePad"] = new Thickness(side, 12, side, 32);
        _strip.Margin = new Thickness(side - 10, 6, side, 0);
        _title.Margin = new Thickness(side, 22, side, 0);
    }

    public void OnShown() { Select(Current); Enter(); }

    public void SetLayout(WidthClass width)
    {
        _width = width;
        ApplyPadding();
        (_host.Content as IPage)?.SetLayout(width);
    }

    public void Reload()
    {
        if (_host.Content is IRefreshable r) r.Reload(); else (_host.Content as IPage)?.OnShown();
    }

    /// <summary>A tab's page, made (once) without showing it: the search box reads the settings it offers.</summary>
    public UserControl Made(string key)
    {
        if (!_made.TryGetValue(key, out var page))
        {
            page = _tabs.First(t => t.Key == key).Make();
            if (_tabs.Count > 1 && page.FindName("Header") is FrameworkElement h) h.Visibility = Visibility.Collapsed;
            _made[key] = page;
        }
        return page;
    }

    /// <summary>The page shown now, for pages that talk to each other (Overview → Startup).</summary>
    public UserControl? Page => _host.Content as UserControl;
}
