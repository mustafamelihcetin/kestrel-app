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
    public string SizeText => App.SizeBytes > 0 ? Format.Bytes(App.SizeBytes) : App.MeasuredBytes > 0 ? "≈ " + Format.Bytes(App.MeasuredBytes) : "";
    public string? SizeTip => App.SizeBytes == 0 && App.MeasuredBytes > 0 ? Loc.T("Measured from its folder; the installer didn't say.", "Klasöründen ölçüldü; kurulum bildirmemişti.") : null;
    public Visibility BrokenVisibility => App.Broken ? Visibility.Visible : Visibility.Collapsed;
    public string BrokenText => Loc.T("Uninstaller missing", "Kaldırıcısı yok");
    public Brush BadgeBrush => Application.Current.TryFindResource("Caution") is SolidColorBrush b ? new SolidColorBrush(b.Color) { Opacity = 0.2 } : Brushes.Transparent;
    public ImageSource? Icon { get; set; }
    public Visibility GlyphVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;
    public string UninstallLabel => App.Broken ? Loc.T("Force remove", "Zorla kaldır") : Loc.T("Uninstall", "Kaldır");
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

public partial class AppsPage : UserControl, IPage, IRefreshable
{
    bool _stale;
    bool _busy;
    List<AppVm> _all = [];
    bool _loaded;
    string _lastApp = "";

    public AppsPage()
    {
        InitializeComponent();
        // Undo in History (or a change on another page) must not leave this page showing the old state.
        Journal.Shared.Changed += () => Dispatcher.BeginInvoke(() => { if (!IsVisible) _stale = true; });
        Header.Text = Loc.T("Apps", "Uygulamalar");
        HuntButton.Content = Loc.T("Find by window", "Pencereden bul");
        HuntButton.ToolTip = Loc.T("Click, then click any program's window: Kestrel finds it in the list.", "Tıkla, sonra herhangi bir programın penceresine tıkla: Kestrel onu listede bulur.");
        MoreButton.Content = Loc.T("More ▾", "Diğer ▾");
        WatchItem.Header = Loc.T("Watch an install", "Kurulumu izle");
        WatchItem.ToolTip = Loc.T("Click before installing something, then again when it's done. Kestrel remembers what it added, to remove it exactly later.",
                                  "Bir şey kurmadan önce, bitince bir kez daha tıkla. Kestrel eklenenleri hatırlar, kaldırırken tam olarak onları siler.");
        WingetItem.Header = Loc.T("Update all apps (winget)", "Tüm uygulamaları güncelle (winget)");
        StoreItem.Header = Loc.T("Store apps…", "Mağaza uygulamaları…");
        BuiltInsItem.Header = Loc.T("Apps that came with Windows…", "Windows'un hazır uygulamaları…");
        Show.ItemsSource = new[] { Loc.T("Apps", "Uygulamalar"), Loc.T("Drivers and components", "Donanım sürücüleri ve sistem parçaları"), Loc.T("Broken uninstallers", "Kaldırıcısı bozuk olanlar"), Loc.T("Everything", "Hepsi") };
        Show.SelectedIndex = 0;
        System.Windows.Automation.AutomationProperties.SetName(Show, Loc.T("Show", "Göster"));
        SearchBox.Attach(Search, Loc.T("Search apps", "Uygulama ara"));
        Sort.ItemsSource = new[] { Loc.T("By name", "Ada göre"), Loc.T("Largest first", "En büyük önce"), Loc.T("Newest first", "En yeni önce") };
        Sort.SelectedIndex = 0;
        System.Windows.Automation.AutomationProperties.SetName(Sort, Loc.T("Sort", "Sırala"));
        System.Windows.Automation.AutomationProperties.SetName(List, Loc.T("Installed apps", "Kurulu uygulamalar"));
        LoadingText.Text = Loc.T("Reading installed apps…", "Kurulu uygulamalar okunuyor…");
        RemoveLeftovers.Content = Loc.T("Remove selected", "Seçilenleri kaldır");
        SkipLeftovers.Content = Loc.T("Keep everything", "Hiçbirini silme");
    }

    public void Reload() => _ = Load();

    public void OnShown() { if (!_loaded || _stale) { _loaded = true; _stale = false; _ = Load(); } }
    public void SetLayout(WidthClass w) => Search.Width = w == WidthClass.Narrow ? 200 : 260;

    bool _readOnce;

    async Task Load()
    {
        Loading.Visibility = Visibility.Visible;
        var apps = await SystemState.InstalledApps(refresh: _readOnce);
        _readOnce = true;
        _all = await Task.Run(() => apps.Select(a => new AppVm(a) { Icon = FileIcons.For(a.IconPath) }).ToList());
        Loading.Visibility = Visibility.Collapsed;
        UpdateSummary();
        Apply();
        _ = Reconcile();
        // Sizes the installers didn't report, measured in the background; the list fills in when done.
        await Task.Run(() => InstalledApps.MeasureMissing(_all.Select(a => a.App).ToList()));
        UpdateSummary();
        Apply();
    }

    void UpdateSummary()
    {
        int apps = _all.Count(a => !a.App.IsComponent), broken = _all.Count(a => a.App.Broken);
        Summary.Text = Loc.T("Installed programs. Uninstalling also finds what they leave behind.", "Kurulu programlar. Kaldırırken geride bıraktıklarını da bulur.");
        Stats.Set([
            new("\uE71D", apps.ToString(), Loc.T("apps", "uygulama"), Tone.Accent),
            new("\uEDA2", Format.Bytes(_all.Sum(a => a.App.Bytes)), Loc.T("on disk", "diskte"), Tone.Info),
            new("\uEA86", (_all.Count - apps).ToString(), Loc.T("drivers and components", "sürücü ve sistem parçası"), Tone.Neutral),
            new("\uE7BA", broken.ToString(), Loc.T("missing uninstaller", "kaldırıcısı yok"), broken > 0 ? Tone.Caution : Tone.Success),
        ]);
    }

    void OnFilter(object sender, RoutedEventArgs e) => Apply();

    void OnMore(object sender, RoutedEventArgs e)
    {
        MoreButton.ContextMenu.PlacementTarget = MoreButton;
        MoreButton.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        MoreButton.ContextMenu.IsOpen = true;
    }

    /// <summary>Revo's "Hunter mode" without dragging: the next window the user clicks names the program.</summary>
    async void OnHunt(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnHuntCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnHuntCore(object sender, RoutedEventArgs e)
    {
        var me = Window.GetWindow(this)!;
        var own = new System.Windows.Interop.WindowInteropHelper(me).Handle;
        Banner.Show(BannerKind.Info, Loc.T("Now click the window of the program you want to find (10 seconds).", "Şimdi bulmak istediğin programın penceresine tıkla (10 saniye)."));
        me.WindowState = WindowState.Minimized;
        string? path = null;
        for (int i = 0; i < 50 && path is null; i++)
        {
            await Task.Delay(200);
            var h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero || h == own) continue;
            Native.GetWindowThreadProcessId(h, out var pid);
            try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); if (p.ProcessName is not ("explorer" or "ShellExperienceHost" or "SearchHost" or "StartMenuExperienceHost")) path = p.MainModule?.FileName; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        me.WindowState = WindowState.Normal; me.Activate();
        if (path is null) { Banner.Show(BannerKind.Info, Loc.T("No program window was clicked.", "Bir program penceresine tıklanmadı.")); return; }
        var hit = _all.FirstOrDefault(a => a.App.InstallLocation.Length > 3 && path.StartsWith(a.App.InstallLocation.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                  ?? _all.FirstOrDefault(a => Leftovers.Match(System.IO.Path.GetFileNameWithoutExtension(path), a.Name, a.App.Publisher) == Confidence.High);
        if (hit is null) { Banner.Show(BannerKind.Caution, Loc.T($"{System.IO.Path.GetFileName(path)} isn't in the installed apps list (it may be portable or a Store app).", $"{System.IO.Path.GetFileName(path)} kurulu uygulamalar listesinde yok (taşınabilir ya da Mağaza uygulaması olabilir).")); return; }
        Show.SelectedIndex = 3;
        Search.Text = hit.Name;
        List.SelectedItem = hit; List.ScrollIntoView(hit);
        Banner.Show(BannerKind.Success, Loc.T($"Found: {hit.Name}", $"Bulundu: {hit.Name}"));
    }

    /// <summary>From the title-bar search: show everything, filtered to this name.</summary>
    public void Find(string name) { Show.SelectedIndex = 3; Search.Text = name; }

    void Apply()
    {
        if (Sort is null || Search is null || Show is null) return;
        var q = Search.Text.Trim();
        IEnumerable<AppVm> items = _all;
        items = Show.SelectedIndex switch
        {
            0 => items.Where(a => !a.App.IsComponent),
            1 => items.Where(a => a.App.IsComponent),
            2 => items.Where(a => a.App.Broken),
            _ => items,
        };
        if (q.Length > 0) items = items.Where(a => a.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || a.App.Publisher.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        items = Sort.SelectedIndex switch
        {
            1 => items.OrderByDescending(a => a.App.Bytes),
            2 => items.OrderByDescending(a => a.App.Installed ?? DateTime.MinValue),
            _ => items,
        };
        List.ItemsSource = items.ToList();
    }

    async void OnUninstall(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnUninstallCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnUninstallCore(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: AppVm v } b) return;
        if (v.App.Broken)
        {
            // Forced uninstall: nothing to run, so go straight to what it left; its list entry is one of them.
            Banner.Show(BannerKind.Info, Loc.T($"{v.Name}'s uninstaller is gone. Looking for what it left…", $"{v.Name} kaldırıcısı yok. Geride bıraktıkları aranıyor…"));
            var keep = _all.Where(a => a != v).Select(a => a.App).ToList();
            var found = await Task.Run(() => Leftovers.Find(v.App, keep));
            Banner.Hide();
            ShowLeftoverCard(v.Name, found);
            return;
        }
        if (Kestrel.Controls.Dialog.Show(Window.GetWindow(this)!, Loc.T($"Uninstall {v.Name}? Its own uninstaller will open.", $"{v.Name} kaldırılsın mı? Kendi kaldırıcısı açılacak."),
                "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        b.IsEnabled = false;
        if (!await UninstallOne(v, quiet: false)) { b.IsEnabled = true; return; }
        await ShowLeftovers([v]);
    }

    void OnSelect(object sender, RoutedEventArgs e) => UpdateBatch();

    HashSet<string>? _before;

    async void OnWatch(object sender, RoutedEventArgs e)
    {
        WatchItem.IsEnabled = false;
        try
        {
            if (_before is null)
            {
                _before = await Task.Run(InstallWatch.Snapshot);
                WatchItem.Header = Loc.T("Install finished — show changes", "Kurulum bitti — değişiklikleri göster");
                HuntButton.Visibility = Visibility.Collapsed;
                MoreButton.Content = Loc.T("Install finished? ▾", "Kurulum bitti mi? ▾");
                Banner.Show(BannerKind.Info, Loc.T("Ready. Install the program now, then press the button again.", "Hazır. Programı şimdi kur, sonra düğmeye tekrar bas."));
                return;
            }
            var added = InstallWatch.Added(_before, await Task.Run(InstallWatch.Snapshot));
            _before = null;
            WatchItem.Header = Loc.T("Watch an install", "Kurulumu izle");
            HuntButton.Visibility = Visibility.Visible;
            MoreButton.Content = Loc.T("More ▾", "Diğer ▾");
            InstallWatch.Save(added);
            if (added.Count == 0) { Banner.Show(BannerKind.Info, Loc.T("Nothing new was added.", "Yeni bir şey eklenmedi.")); return; }
            string Kind(string k) => k switch
            {
                "folder" => Loc.T("Folder", "Klasör"), "app" => Loc.T("App", "Uygulama"),
                "startup" => Loc.T("Starts with Windows", "Windows ile açılır"), "service" => Loc.T("Service", "Hizmet"), _ => k,
            };
            Banner.Hide();
            Kestrel.Controls.Dialog.Show(Window.GetWindow(this)!, Loc.T("The installer added (Kestrel will remember this when you uninstall it):\n\n", "Kurulum şunları ekledi (kaldırırken Kestrel bunu hatırlayacak):\n\n") + string.Join("\n", added.Take(40).Select(a => $"• {Kind(a.Kind)}: {a.Item}"))
                            + (added.Count > 40 ? $"\n… +{added.Count - 40}" : ""), "Kestrel", MessageBoxButton.OK, MessageBoxImage.Information);
            await Load();
        }
        finally { WatchItem.IsEnabled = true; }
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
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnBatchCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnBatchCore(object sender, RoutedEventArgs e)
    {
        var picked = _all.Where(a => a.Selected && !a.App.Broken).ToList();
        if (picked.Count == 0) return;
        var list = string.Join("\n", picked.Select(p => "• " + p.Name));
        if (Kestrel.Controls.Dialog.Show(Window.GetWindow(this)!, Loc.T($"Uninstall these {picked.Count} apps, one after another?\n\n{list}\n\nSome will open their own uninstaller.",
                                                          $"Bu {picked.Count} uygulama sırayla kaldırılsın mı?\n\n{list}\n\nBazıları kendi kaldırıcısını açacak."),
                "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        BatchButton.IsEnabled = false;
        var done = new List<AppVm>();
        int waiting = 0;
        foreach (var v in picked)
            switch (await UninstallOne(v, quiet: true, inBatch: true))
            {
                case Outcome.Removed: done.Add(v); break;
                case Outcome.Waiting: waiting++; break;
            }
        BatchButton.IsEnabled = true;
        UpdateBatch();
        int failed = picked.Count - done.Count - waiting;
        if (done.Count < picked.Count)
            Banner.Show(BannerKind.Info, (Loc.IsTurkish ? $"{picked.Count} uygulamanın {done.Count} tanesi kaldırıldı." : $"{done.Count} of {picked.Count} removed.")
                + (waiting > 0 ? Loc.T($" {waiting} still finishing (Steam and similar ask you first); Kestrel notices when they're gone.", $" {waiting} tanesi hâlâ bitiyor (Steam gibi olanlar önce sana sorar); bittiğinde Kestrel fark eder.") : "")
                + (failed > 0 ? Loc.T($" {failed} could not be removed.", $" {failed} tanesi kaldırılamadı.") : ""));
        if (done.Count > 0) await ShowLeftovers(done, keepBanner: done.Count < picked.Count);
    }

    enum Outcome { Removed, Waiting, Failed }

    async Task<bool> UninstallOne(AppVm v, bool quiet) => await UninstallOne(v, quiet, inBatch: false) == Outcome.Removed;

    /// <summary>Runs the uninstaller. If the program is still there when that returns, it isn't a failure yet: Steam,
    /// Epic and the like hand the job to their own window and ask first. Kestrel keeps watching (also across restarts)
    /// and finishes the job (History, leftovers) the moment the program is gone.</summary>
    async Task<Outcome> UninstallOne(AppVm v, bool quiet, bool inBatch)
    {
        var launcher = InstalledApps.Launcher(v.App);
        Banner.Show(BannerKind.Info, launcher is null
            ? Loc.T($"Waiting for {v.Name}'s uninstaller to finish…", $"{v.Name} kaldırıcısının bitmesi bekleniyor…")
            : Loc.T($"{v.Name} is removed by {launcher}. Confirm it in the {launcher} window (it may be behind other windows or by the clock); Kestrel notices when it's gone.",
                    $"{v.Name}, {launcher} üzerinden kaldırılıyor. {launcher} penceresinde onayla (başka pencerelerin arkasında ya da saatin yanında olabilir); bittiğinde Kestrel fark eder."));
        try { await InstalledApps.Uninstall(v.App, quiet, graceSeconds: launcher is not null ? 15 : inBatch ? 20 : 120); }
        catch (Exception ex) { Banner.Show(BannerKind.Critical, ex.Message); return Outcome.Failed; }
        if (InstalledApps.StillInstalled(v.App))
        {
            PendingUninstalls.Add(v.App);
            _ = WatchUntilGone(v);
            if (!inBatch && launcher is null)
                Banner.Show(BannerKind.Info, Loc.T($"{v.Name} isn't gone yet. If its uninstaller (or Steam) is asking you something, answer it; Kestrel notices when it's done and shows what it left behind.",
                                                   $"{v.Name} henüz kaldırılmadı. Kaldırıcısı (ya da Steam) sana bir şey soruyorsa yanıtla; bittiğinde Kestrel fark edip geride kalanları gösterecek."));
            return Outcome.Waiting;
        }
        Finished(v);
        return Outcome.Removed;
    }

    /// <summary>The program is gone: History, off the list, nothing left to watch.</summary>
    void Finished(AppVm v)
    {
        PendingUninstalls.Remove(v.App);
        Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Uninstalled {v.Name}", $"{v.Name} kaldırıldı"), Kind = "uninstall", CanUndo = false });
        v.Selected = false;
        _all.Remove(v);
        Apply();
        UpdateSummary();
    }

    readonly HashSet<string> _watching = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Checks every few seconds for up to an hour; after that the next start of the page picks it up again.</summary>
    async Task WatchUntilGone(AppVm v)
    {
        if (!_watching.Add(v.App.RegistryKey)) return;
        try
        {
            for (int i = 0; i < 1200; i++)
            {
                await Task.Delay(3000);
                if (InstalledApps.StillInstalled(v.App)) continue;
                // Leftovers are only offered when no other step is on screen; otherwise after it.
                while (_busy || LeftoverCard.Visibility == Visibility.Visible) await Task.Delay(1000);
                Finished(v);
                await ShowLeftovers([v]);
                return;
            }
        }
        finally { _watching.Remove(v.App.RegistryKey); }
    }

    /// <summary>On load: uninstalls that finished while Kestrel wasn't watching are recorded now; the rest are watched again.</summary>
    async Task Reconcile()
    {
        foreach (var app in PendingUninstalls.All())
        {
            var v = _all.FirstOrDefault(a => a.App.RegistryKey.Equals(app.RegistryKey, StringComparison.OrdinalIgnoreCase));
            if (v is not null) { _ = WatchUntilGone(v); continue; }
            // Already gone from the list: it finished meanwhile.
            var gone = new AppVm(app);
            PendingUninstalls.Remove(app);
            Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Uninstalled {app.Name}", $"{app.Name} kaldırıldı"), Kind = "uninstall", CanUndo = false });
            while (LeftoverCard.Visibility == Visibility.Visible) await Task.Delay(1000);
            await ShowLeftovers([gone]);
        }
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
        ShowLeftoverCard(names, leftovers);
    }

    void ShowLeftoverCard(string names, List<Leftover> leftovers)
    {
        _lastApp = names;
        if (leftovers.Count == 0) { Banner.Show(BannerKind.Info, Loc.T("Nothing left behind was found.", "Geride kalan bir şey bulunmadı.")); return; }
        LeftoverTitle.Text = Loc.T($"{names} left {leftovers.Count} thing(s) behind", $"{names} geride {leftovers.Count} şey bıraktı");
        LeftoverNote.Text = Loc.T("Folders go to the Recycle Bin; registry keys are backed up first. Only sure matches are ticked.",
                                  "Klasörler Geri Dönüşüm Kutusu'na gider; kayıt anahtarları önce yedeklenir. Yalnız kesin eşleşmeler işaretli.");
        LeftoverList.ItemsSource = leftovers.Select(l => new LeftoverVm(l)).ToList();
        LeftoverCard.Visibility = Visibility.Visible;
    }

    async void OnRemoveLeftovers(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnRemoveLeftoversCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnRemoveLeftoversCore(object sender, RoutedEventArgs e)
    {
        var chosen = (LeftoverList.ItemsSource as List<LeftoverVm>)?.Where(l => l.Selected).Select(l => l.Item).ToList() ?? [];
        LeftoverCard.Visibility = Visibility.Collapsed;
        if (chosen.Count == 0) return;
        await Safety.Before(Banner, Loc.T("app leftovers", "silinen programlardan kalanlar"));
        var (n, failed) = Leftovers.Remove(chosen, _lastApp, Journal.Shared);
        Banner.Show(failed.Count == 0 ? BannerKind.Success : BannerKind.Caution,
            Loc.T($"Removed {n} leftover(s).", $"Kalan {n} öğe kaldırıldı.") + (failed.Count > 0 ? " " + string.Join("; ", failed) : ""));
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

static class Native
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    internal static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
