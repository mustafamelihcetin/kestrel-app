using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.ContextMenu;
using Kestrel.Core.History;

namespace Kestrel.Pages;

public sealed class MenuVm(MenuEntry e) : INotifyPropertyChanged
{
    public MenuEntry E { get; } = e;
    public ImageSource? Icon { get; init; }
    public string Name => E.Name;
    public bool On => E.Enabled;
    public bool CanChange => !E.NeedsAdmin || Elevation.IsAdmin;
    public string Detail => string.Join(" · ", new[]
    {
        E.Publisher,
        string.Join(", ", E.Places.Select(p => p switch
        {
            MenuPlace.Files => Loc.T("files", "dosyalar"), MenuPlace.Folders => Loc.T("folders", "klasörler"),
            MenuPlace.Background => Loc.T("empty space", "boş alan"), _ => Loc.T("drives", "sürücüler"),
        })),
        E.NeedsAdmin && !Elevation.IsAdmin ? Loc.T("needs admin", "yönetici gerekir") : "",
    }.Where(s => s.Length > 0));
    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
    public event PropertyChangedEventHandler? PropertyChanged;
    public override string ToString() => $"{Name}, {(On ? Loc.T("shown", "gösteriliyor") : Loc.T("hidden", "gizli"))}";
}

/// <summary>What programs added to the right-click menu, each with a switch. Windows' own entries aren't listed.</summary>
public partial class ContextMenuPage : UserControl, IPage, IRefreshable
{
    bool _stale;
    bool _busy;
    bool _loaded;

    public ContextMenuPage()
    {
        InitializeComponent();
        // Undo in History (or a change on another page) must not leave this page showing the old state.
        Journal.Shared.Changed += () => Dispatcher.BeginInvoke(() => { if (!IsVisible) _stale = true; });
        Header.Text = Loc.T("Right-click menu", "Sağ tık menüsü");
        Summary.Text = Loc.T("Entries programs added to the right-click menu. Hide the ones you never use; each switches back exactly as it was. Windows' own entries aren't listed.",
                             "Programların sağ tık menüsüne eklediği girişler. Hiç kullanmadıklarını gizle; her biri tam eski hâline döner. Windows'un kendi girişleri listelenmez.");
        RescanButton.Content = Loc.T("Rescan", "Yeniden tara");
        ExplorerButton.Content = Loc.T("Restart Explorer", "Explorer'ı yeniden başlat");
        System.Windows.Automation.AutomationProperties.SetName(List, Header.Text);
    }

    void UpdateStats(IReadOnlyCollection<MenuVm> items)
    {
        int hidden = items.Count(i => !i.On);
        Stats.Set([
            new("\uE8FD", items.Count.ToString(), Loc.T("added by programs", "programların eklediği"), Tone.Accent),
            new("\uE7B3", (items.Count - hidden).ToString(), Loc.T("showing", "görünüyor"), Tone.Info),
            new("\uED1A", hidden.ToString(), Loc.T("hidden by you", "gizlediğin"), Tone.Success),
        ]);
    }

    public void OnShown() { if (!_loaded || _stale) { _loaded = true; _stale = false; _ = Load(); } }
    public void SetLayout(WidthClass w) { }
    public void Reload() => _ = Load();

    async Task Load()
    {
        Loading.Visibility = Visibility.Visible; Empty.Visibility = Visibility.Collapsed; RescanButton.IsEnabled = false;
        var items = await Task.Run(() => ContextMenus.Scan().Select(e => new MenuVm(e) { Icon = FileIcons.For(e.Program) }).ToList());
        List.ItemsSource = items;
        UpdateStats(items);
        Loading.Visibility = Visibility.Collapsed; RescanButton.IsEnabled = true;
        Empty.Text = Loc.T("No program has added anything to the right-click menu.", "Hiçbir program sağ tık menüsüne bir şey eklememiş.");
        Empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!Elevation.IsAdmin && items.Any(i => i.E.NeedsAdmin))
            Banner.Show(BannerKind.Info, Loc.T("Most of these are set for every user, so changing them needs admin.", "Bunların çoğu tüm kullanıcılar için ayarlı; değiştirmek yönetici gerektirir."),
                        Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
    }

    void OnRescan(object sender, RoutedEventArgs e) => _ = Load();

    async void OnToggle(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnToggleCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnToggleCore(object sender, RoutedEventArgs e)
    {
        if (sender is not Kestrel.Controls.Switch { Tag: MenuVm v }) return;
        try
        {
            await Safety.Before(Banner, Loc.T("right-click menu", "sağ tık menüsü"));
            ContextMenus.Set(v.E, !v.E.Enabled, Journal.Shared);
            v.Refresh();
            if (List.ItemsSource is IReadOnlyCollection<MenuVm> all) UpdateStats(all);
            ExplorerButton.Visibility = Visibility.Visible;
            Banner.Show(BannerKind.Success, v.E.Enabled
                ? Loc.T($"{v.Name} is back in the menu.", $"{v.Name} menüye geri geldi.")
                : Loc.T($"{v.Name} is hidden. You can switch it back here or in History.", $"{v.Name} gizlendi. Buradan ya da Geçmiş'ten geri açabilirsin."));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            v.Refresh();
            Banner.Show(BannerKind.Caution, Loc.T("Windows didn't allow this change. Run Kestrel as admin.", "Windows bu değişikliğe izin vermedi. Kestrel'i yönetici olarak çalıştır."));
        }
    }

    void OnRestartExplorer(object sender, RoutedEventArgs e)
    {
        foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
        // Windows restarts the shell by itself; start it in case it doesn't.
        _ = Task.Delay(1500).ContinueWith(_ => { if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe"); });
        ExplorerButton.Visibility = Visibility.Collapsed;
    }
}
