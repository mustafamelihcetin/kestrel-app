using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.Apps;
using Kestrel.Core.History;

namespace Kestrel.Pages;

public sealed class AppVm(InstalledApp a)
{
    public InstalledApp App { get; } = a;
    public string Name => App.Name;
    public string Sub => string.Join("  ·  ", new[] { App.Publisher, App.Version, App.Installed?.ToString("d") ?? "" }.Where(s => s.Length > 0));
    public string SizeText => App.SizeBytes > 0 ? Format.Bytes(App.SizeBytes) : "";
    public ImageSource? Icon { get; set; }
    public Visibility GlyphVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;
    public string UninstallLabel => Loc.T("Uninstall", "Kaldır");
    public string UninstallName => Loc.T($"Uninstall {Name}", $"{Name} kaldır");
    public override string ToString() => $"{Name}, {Sub}";
}

public sealed class LeftoverVm(Leftover l)
{
    public Leftover Item { get; } = l;
    public string Path => Item.Path;
    public bool Selected { get; set; } = l.Confidence == Confidence.High;
    public string Sub => $"{Item.Reason} · " + Item.Confidence switch
    {
        Confidence.High => Loc.T("sure", "kesin"),
        Confidence.Medium => Loc.T("likely", "büyük olasılıkla"),
        _ => Loc.T("check first", "önce kontrol et"),
    } + (Item.Bytes > 0 ? $" · {Format.Bytes(Item.Bytes)}" : "");
}

public partial class AppsPage : UserControl, IPage
{
    List<AppVm> _all = [];
    bool _loaded;
    string _lastApp = "";

    public AppsPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Apps", "Uygulamalar");
        WingetButton.Content = Loc.T("Update all apps", "Tüm uygulamaları güncelle");
        WingetButton.ToolTip = Loc.T("Runs “winget upgrade --all” in a window you can watch.", "“winget upgrade --all” komutunu izleyebileceğin bir pencerede çalıştırır.");
        StoreButton.Content = Loc.T("Store apps…", "Mağaza uygulamaları…");
        BuiltInsButton.Content = Loc.T("Apps that came with Windows…", "Windows'un hazır uygulamaları…");
        StoreButton.ToolTip = Loc.T("Microsoft Store apps are managed in Windows Settings.", "Microsoft Store uygulamaları Windows Ayarları'ndan yönetilir.");
        SearchBox.Attach(Search, Loc.T("Search apps", "Uygulama ara"));
        Sort.ItemsSource = new[] { Loc.T("By name", "Ada göre"), Loc.T("Largest first", "En büyük önce"), Loc.T("Newest first", "En yeni önce") };
        Sort.SelectedIndex = 0;
        System.Windows.Automation.AutomationProperties.SetName(Sort, Loc.T("Sort", "Sırala"));
        System.Windows.Automation.AutomationProperties.SetName(List, Loc.T("Installed apps", "Kurulu uygulamalar"));
        LoadingText.Text = Loc.T("Reading installed apps…", "Kurulu uygulamalar okunuyor…");
        RemoveLeftovers.Content = Loc.T("Remove selected", "Seçilenleri kaldır");
        SkipLeftovers.Content = Loc.T("Keep everything", "Hiçbirini silme");
    }

    public void OnShown() { if (!_loaded) { _loaded = true; _ = Load(); } }
    public void SetLayout(WidthClass w) => Search.Width = w == WidthClass.Narrow ? 200 : 260;

    async Task Load()
    {
        Loading.Visibility = Visibility.Visible;
        _all = await Task.Run(() => InstalledApps.Read().Select(a => new AppVm(a) { Icon = FileIcons.For(a.IconPath) }).ToList());
        Loading.Visibility = Visibility.Collapsed;
        Summary.Text = Loc.T($"{_all.Count} desktop apps · {Format.Bytes(_all.Sum(a => a.App.SizeBytes))} reported by their installers",
                             $"{_all.Count} masaüstü uygulaması · kurulumlarının bildirdiği {Format.Bytes(_all.Sum(a => a.App.SizeBytes))}");
        Apply();
    }

    void OnFilter(object sender, RoutedEventArgs e) => Apply();

    void Apply()
    {
        if (Sort is null || Search is null) return;
        var q = Search.Text.Trim();
        IEnumerable<AppVm> items = _all;
        if (q.Length > 0) items = items.Where(a => a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || a.App.Publisher.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        items = Sort.SelectedIndex switch
        {
            1 => items.OrderByDescending(a => a.App.SizeBytes),
            2 => items.OrderByDescending(a => a.App.Installed ?? DateTime.MinValue),
            _ => items,
        };
        List.ItemsSource = items.ToList();
    }

    async void OnUninstall(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AppVm v } b) return;
        if (MessageBox.Show(Window.GetWindow(this)!, Loc.T($"Uninstall {v.Name}? Its own uninstaller will open.", $"{v.Name} kaldırılsın mı? Kendi kaldırıcısı açılacak."),
                "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        b.IsEnabled = false;
        Banner.Show(BannerKind.Info, Loc.T($"Waiting for {v.Name}'s uninstaller to finish…", $"{v.Name} kaldırıcısının bitmesi bekleniyor…"));
        try
        {
            await InstalledApps.Uninstall(v.App);
        }
        catch (Exception ex)
        {
            Banner.Show(BannerKind.Critical, ex.Message);
            b.IsEnabled = true;
            return;
        }
        if (InstalledApps.StillInstalled(v.App))
        {
            Banner.Show(BannerKind.Caution, Loc.T($"{v.Name} is still installed — the uninstaller was cancelled or needs a restart.", $"{v.Name} hâlâ kurulu — kaldırıcı iptal edildi ya da yeniden başlatma gerekiyor."));
            b.IsEnabled = true;
            return;
        }
        Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Uninstalled {v.Name}", $"{v.Name} kaldırıldı"), Kind = "uninstall", CanUndo = false });
        _all.Remove(v);
        Apply();
        var still = _all.Select(a => a.App).ToList();
        var leftovers = await Task.Run(() => Leftovers.Find(v.App, still));
        if (leftovers.Count == 0)
        {
            Banner.Show(BannerKind.Success, Loc.T($"{v.Name} is gone, and it left nothing behind.", $"{v.Name} kaldırıldı ve geride bir şey bırakmadı."));
            return;
        }
        Banner.Hide();
        _lastApp = v.Name;
        LeftoverTitle.Text = Loc.T($"{v.Name} left {leftovers.Count} thing(s) behind", $"{v.Name} geride {leftovers.Count} şey bıraktı");
        LeftoverNote.Text = Loc.T("Folders go to the Recycle Bin; registry keys are backed up first. Only sure matches are ticked.",
                                  "Klasörler Geri Dönüşüm Kutusu'na gider; kayıt anahtarları önce yedeklenir. Yalnız kesin eşleşmeler işaretli.");
        LeftoverList.ItemsSource = leftovers.Select(l => new LeftoverVm(l)).ToList();
        LeftoverCard.Visibility = Visibility.Visible;
    }

    async void OnRemoveLeftovers(object sender, RoutedEventArgs e)
    {
        var chosen = (LeftoverList.ItemsSource as List<LeftoverVm>)?.Where(l => l.Selected).Select(l => l.Item).ToList() ?? [];
        LeftoverCard.Visibility = Visibility.Collapsed;
        if (chosen.Count == 0) return;
        await Safety.Before(Banner, Loc.T("app leftovers", "uygulama artıkları"));
        var (n, failed) = Leftovers.Remove(chosen, _lastApp, Journal.Shared);
        Banner.Show(failed.Count == 0 ? BannerKind.Success : BannerKind.Caution,
            Loc.T($"Removed {n} leftover(s).", $"{n} artık kaldırıldı.") + (failed.Count > 0 ? " " + string.Join("; ", failed) : ""));
    }

    void OnSkipLeftovers(object sender, RoutedEventArgs e) => LeftoverCard.Visibility = Visibility.Collapsed;

    void OnStore(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true });

    void OnWinget(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/k winget upgrade --all --include-unknown") { UseShellExecute = true });
        }
        catch (Exception ex) { Banner.Show(BannerKind.Critical, ex.Message); }
    }

    void OnBuiltIns(object sender, RoutedEventArgs e)
    {
        var w = new BuiltInsWindow { Owner = Window.GetWindow(this) };
        w.ShowDialog();
        if (w.Removed > 0) Banner.Show(BannerKind.Success, Loc.T($"Removed {w.Removed} app(s) that came with Windows. Any can be reinstalled from the Store.",
                                                                 $"Windows'un {w.Removed} hazır uygulaması kaldırıldı. Hepsi Store'dan yeniden yüklenebilir."));
    }
}
