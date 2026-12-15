using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Kestrel.Controls;
using Kestrel.Core;

namespace Kestrel;

/// <summary>One search result: what it is, and where it takes you.</summary>
public sealed record FindHit(string Glyph, string Title, string Kind, Action Go);

/// <summary>Title-bar search: pages and tabs, startup programs, installed apps and tweaks in one list.
/// Up/Down move, Enter opens, Esc closes; Ctrl+K or Ctrl+F focuses it from anywhere.</summary>
public partial class MainWindow
{
    List<FindHit>? _index;
    Task<List<FindHit>>? _building;

    void InitFind()
    {
        var hint = Loc.T("Search programs, apps and settings", "Program, uygulama ya da ayar ara");
        FindHint.Text = hint;
        System.Windows.Automation.AutomationProperties.SetName(Find, hint);
        // Typing replaces the hint and the shortcut badge (the box's clear button takes that spot).
        Find.TextChanged += (_, _) => FindHint.Visibility = FindKey.Visibility = Find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationPropertiesHelp();
        foreach (var k in new[] { Key.K, Key.F })
        {
            var cmd = new RoutedCommand();
            CommandBindings.Add(new CommandBinding(cmd, (_, _) => { Find.Focus(); Find.SelectAll(); }));
            InputBindings.Add(new KeyBinding(cmd, k, ModifierKeys.Control));
        }
    }

    void AutomationPropertiesHelp() =>
        System.Windows.Automation.AutomationProperties.SetAcceleratorKey(Find, "Ctrl+K");

    async Task<List<FindHit>> BuildIndex()
    {
        var list = new List<FindHit>();
        foreach (var e in _entries)
        {
            var entry = e;
            list.Add(new(e.Glyph, e.Label, Loc.T("Page", "Sayfa"), () => Navigate(entry.Key)));
            if ((e.Page ??= e.Make()) is Pages.Section sec)
                foreach (var t in sec.Tabs.Skip(1))
                {
                    var key = t.Key;
                    list.Add(new(e.Glyph, $"{e.Label} › {t.Label}", Loc.T("Page", "Sayfa"), () => Navigate(key)));
                }
        }
        try
        {
            foreach (var t in Core.Tweaks.Catalog.All())
            {
                var id = t.Id;
                list.Add(new("\uE713", t.Name, Loc.T("Tweak", "İnce ayar"), () => { Navigate("tweaks"); Tab<Pages.TweaksPage>("tweaks")?.Spot(id); }));
            }
            // Kestrel's own settings (Care): the result scrolls to the row and outlines it.
            if (_entries.First(x => x.Key == "tweaks").Page is Pages.Section settings && settings.Made("care") is Pages.CarePage care)
                foreach (var (title, row) in care.Settings().ToList())
                {
                    var find = row;
                    list.Add(new("\uE713", title, Loc.T("Setting", "Ayar"), () => { Navigate("care"); Kestrel.Controls.Spotlight.Show(find); }));
                }
            // Pages and settings answer at once; startup entries and apps join when their scans are in.
            _index = list;
            foreach (var s in (await SystemState.Startup()).Select(x => x.Name).Distinct())
            {
                var name = s;
                list.Add(new("\uE7B5", s, Loc.T("Startup", "Başlangıç"), () => { Navigate("startup"); Tab<Pages.StartupPage>("startup")?.Find(name); }));
            }
            foreach (var a in (await SystemState.InstalledApps()).Select(x => x.Name).Distinct())
            {
                var name = a;
                list.Add(new("\uE71D", a, Loc.T("App", "Uygulama"), () => { Navigate("apps"); Tab<Pages.AppsPage>("apps")?.Find(name); }));
            }
        }
        catch (Exception ex) { ErrorLog.Write(ex, "Search index"); }
        return list;
    }

    T? Tab<T>(string section) where T : class => (_entries.First(x => x.Key == section).Page as Pages.Section)?.Page as T;

    async void OnFindFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _index ??= await (_building ??= BuildIndex());
        if (Find.Text.Length > 0) OnFindChanged(Find, null!);
    }

    void OnFindLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Clicking a result moves focus into the popup first; close only when focus left both.
        Dispatcher.BeginInvoke(() => { if (!FindPopup.IsKeyboardFocusWithin && !Find.IsKeyboardFocused) FindPopup.IsOpen = false; },
            System.Windows.Threading.DispatcherPriority.Input);
    }

    async void OnFindChanged(object sender, TextChangedEventArgs? e)
    {
        var q = Find.Text.Trim();
        if (q.Length == 0) { FindPopup.IsOpen = false; return; }
        _index ??= await (_building ??= BuildIndex());
        if (q != Find.Text.Trim()) return; // typed on while the index was being built: the newer call answers
        var tr = System.Globalization.CultureInfo.GetCultureInfo(Loc.IsTurkish ? "tr-TR" : "en-US").CompareInfo;
        bool Has(string s) => tr.IndexOf(s, q, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
        bool Starts(string s) => tr.IsPrefix(s, q, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace);
        var hits = _index.Where(h => Has(h.Title)).OrderByDescending(h => Starts(h.Title)).ThenBy(h => h.Kind == Loc.T("Page", "Sayfa") ? 0 : 1).ThenBy(h => h.Title.Length).Take(9).ToList();
        FindList.ItemsSource = hits;
        FindList.SelectedIndex = hits.Count > 0 ? 0 : -1;
        FindEmpty.Text = Loc.T($"Nothing matches \"{q}\".", $"\"{q}\" ile eşleşen bir şey yok.");
        FindEmpty.Visibility = hits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        FindPopup.IsOpen = true;
    }

    void OnFindKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when FindList.Items.Count > 0:
                FindList.SelectedIndex = Math.Min(FindList.SelectedIndex + 1, FindList.Items.Count - 1); FindList.ScrollIntoView(FindList.SelectedItem); e.Handled = true; break;
            case Key.Up when FindList.Items.Count > 0:
                FindList.SelectedIndex = Math.Max(FindList.SelectedIndex - 1, 0); FindList.ScrollIntoView(FindList.SelectedItem); e.Handled = true; break;
            case Key.Enter when FindList.SelectedItem is FindHit h:
                Open(h); e.Handled = true; break;
            case Key.Escape:
                if (Find.Text.Length > 0) Find.Clear(); else Nav.Focus();
                FindPopup.IsOpen = false; e.Handled = true; break;
        }
    }

    void OnFindClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is FindHit h) Open(h);
    }

    void Open(FindHit h)
    {
        FindPopup.IsOpen = false;
        Find.Clear();
        // Let the page appear first, then filter it.
        Dispatcher.BeginInvoke(h.Go, System.Windows.Threading.DispatcherPriority.Background);
    }

    /// <summary>The search box needs room: hide it when the window is narrow.</summary>
    void ApplyFindWidth(double width)
    {
        FindHost.Visibility = width >= 900 ? Visibility.Visible : Visibility.Collapsed;
        FindHost.Width = Math.Min(440, Math.Max(280, width * 0.34));
    }
}
