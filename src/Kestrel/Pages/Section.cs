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
    readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, Margin = new(28, 18, 32, 0) };
    readonly ContentControl _host = new() { Focusable = false };
    WidthClass _width = WidthClass.Wide;

    public string Current { get; private set; }
    public IReadOnlyList<Tab> Tabs => _tabs;

    public Section(string title, params Tab[] tabs)
    {
        _tabs = [.. tabs];
        Current = _tabs[0].Key;
        var grid = new Grid();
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
            grid.Children.Add(_strip);
        }
        Grid.SetRow(_host, 1);
        grid.Children.Add(_host);
        Content = grid;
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
        Current = key;
        _host.Content = page;
        if (page is IPage p) { p.SetLayout(_width); p.OnShown(); }
        if (Window.GetWindow(this) is { } w) w.Title = $"{tab.Label} – Kestrel";
    }

    public void OnShown() => Select(Current);

    public void SetLayout(WidthClass width)
    {
        _width = width;
        (_host.Content as IPage)?.SetLayout(width);
    }

    public void Reload()
    {
        if (_host.Content is IRefreshable r) r.Reload(); else (_host.Content as IPage)?.OnShown();
    }

    /// <summary>The page shown now, for pages that talk to each other (Overview → Startup).</summary>
    public UserControl? Page => _host.Content as UserControl;
}
