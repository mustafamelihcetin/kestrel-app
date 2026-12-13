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
    public bool Selected { get; set; }
    public string SelectName => Loc.T($"Select {Name} to uninstall with others", $"{Name} toplu kaldırma için seç");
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
        WatchButton.Content = Loc.T("Watch an install", "Kurulumu izle");
        WatchButton.ToolTip = Loc.T("Click before installing something, then again when it's done: Kestrel shows what the installer added.",
                                    "Bir şey kurmadan önce tıkla, bitince tekrar tıkla: Kestrel kurulumun neler eklediğini gösterir.");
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
        if (!await UninstallOne(v, quiet: false)) { b.IsEnabled = true; return; }
        await ShowLeftovers([v]);
    }

    void OnSelect(object sender, RoutedEventArgs e) => UpdateBatch();

    HashSet<string>? _before;

    async void OnWatch(object sender, RoutedEventArgs e)
    {
        WatchButton.IsEnabled = false;
        try
        {
            if (_before is null)
            {
                _before = await Task.Run(InstallWatch.Snapshot);
                WatchButton.Content = Loc.T("Install finished — show changes", "Kurulum bitti — değişiklikleri göster");
                Banner.Show(BannerKind.Info, Loc.T("Ready. Install the program now, then press the button again.", "Hazır. Programı şimdi kur, sonra düğmeye tekrar bas."));
                return;
            }
            var added = InstallWatch.Added(_before, await Task.Run(InstallWatch.Snapshot));
            _before = null;
            WatchButton.Content = Loc.T("Watch an install", "Kurulumu izle");
            if (added.Count == 0) { Banner.Show(BannerKind.Info, Loc.T("Nothing new was added.", "Yeni bir şey eklenmedi.")); return; }
            string Kind(string k) => k switch
            {
                "folder" => Loc.T("Folder", "Klasör"), "app" => Loc.T("App", "Uygulama"),
                "startup" => Loc.T("Starts with Windows", "Windows ile açılır"), "service" => Loc.T("Service", "Hizmet"), _ => k,
            };
            Banner.Hide();
            MessageBox.Show(Window.GetWindow(this)!, Loc.T("The installer added:\n\n", "Kurulum şunları ekledi:\n\n") + string.Join("\n", added.Take(40).Select(a => $"• {Kind(a.Kind)}: {a.Item}"))
                            + (added.Count > 40 ? $"\n… +{added.Count - 40}" : ""), "Kestrel", MessageBoxButton.OK, MessageBoxImage.Information);
            await Load();
        }
        finally { WatchButton.IsEnabled = true; }
    }

    void UpdateBatch()
    {
        int n = _all.Count(a => a.Selected);
        BatchButton.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        BatchButton.Content = Loc.T($"Uninstall {n} selected", $"Seçilen {n} uygulamayı kaldır");
    }

    /// <summary>One after another; apps that offer a quiet uninstaller use it, the rest open their own.</summary>
    async void OnBatch(object sender, RoutedEventArgs e)
    {
        var picked = _all.Where(a => a.Selected).ToList();
        if (picked.Count == 0) return;
        var list = string.Join("\n", picked.Select(p => "• " + p.Name));
        if (MessageBox.Show(Window.GetWindow(this)!, Loc.T($"Uninstall these {picked.Count} apps, one after another?\n\n{list}\n\nSome will open their own uninstaller.",
                                                          $"Bu {picked.Count} uygulama sırayla kaldırılsın mı?\n\n{list}\n\nBazıları kendi kaldırıcısını açacak."),
                "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        BatchButton.IsEnabled = false;
        var done = new List<AppVm>();
        foreach (var v in picked) if (await UninstallOne(v, quiet: true)) done.Add(v);
        BatchButton.IsEnabled = true;
        UpdateBatch();
        if (done.Count < picked.Count)
            Banner.Show(BannerKind.Caution, Loc.T($"{done.Count} of {picked.Count} removed. The rest are still installed.", $"{picked.Count} uygulamanın {done.Count} tanesi kaldırıldı. Diğerleri hâlâ kurulu."));
        if (done.Count > 0) await ShowLeftovers(done, keepBanner: done.Count < picked.Count);
    }

    async Task<bool> UninstallOne(AppVm v, bool quiet)
    {
        Banner.Show(BannerKind.Info, Loc.T($"Waiting for {v.Name}'s uninstaller to finish…", $"{v.Name} kaldırıcısının bitmesi bekleniyor…"));
        try { await InstalledApps.Uninstall(v.App, quiet); }
        catch (Exception ex) { Banner.Show(BannerKind.Critical, ex.Message); return false; }
        if (InstalledApps.StillInstalled(v.App))
        {
            Banner.Show(BannerKind.Caution, Loc.T($"{v.Name} is still installed — the uninstaller was cancelled or needs a restart.", $"{v.Name} hâlâ kurulu — kaldırıcı iptal edildi ya da yeniden başlatma gerekiyor."));
            return false;
        }
        Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Uninstalled {v.Name}", $"{v.Name} kaldırıldı"), Kind = "uninstall", CanUndo = false });
        v.Selected = false;
        _all.Remove(v);
        Apply();
        return true;
    }

    async Task ShowLeftovers(List<AppVm> gone, bool keepBanner = false)
    {
        var still = _all.Select(a => a.App).ToList();
        var leftovers = await Task.Run(() => gone.SelectMany(v => Leftovers.Find(v.App, still)).DistinctBy(l => l.Path).ToList());
        var names = string.Join(", ", gone.Select(v => v.Name));
        if (leftovers.Count == 0)
        {
            if (!keepBanner) Banner.Show(BannerKind.Success, Loc.T($"{names}: removed, nothing left behind.", $"{names}: kaldırıldı, geride bir şey kalmadı."));
            return;
        }
        if (!keepBanner) Banner.Hide();
        _lastApp = names;
        LeftoverTitle.Text = Loc.T($"{names} left {leftovers.Count} thing(s) behind", $"{names} geride {leftovers.Count} şey bıraktı");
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
