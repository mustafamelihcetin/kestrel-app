using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.History;

namespace Kestrel.Pages;

/// <summary>One repair tool row. While it runs, the row itself shows the progress and the time left; nothing else opens.</summary>
public sealed class ToolVm(string id, string glyph, string title, string description, string typical, bool elevated, bool restart) : System.ComponentModel.INotifyPropertyChanged
{
    public string Id { get; } = id;
    public string Glyph { get; } = glyph;
    public string Title { get; } = title;
    public string Description { get; } = description;
    public bool Elevated { get; } = elevated;
    public bool Restart { get; } = restart;

    bool _running;
    double _done;
    bool _knowsDone;
    string _status = "";
    DateTime _start;

    public bool Running { get => _running; set { _running = value; Changed(nameof(Running)); Changed(nameof(ActionLabel)); Changed(nameof(CanRun)); Changed(nameof(Detail)); } }
    public bool CanRun => !_running;
    public double Done => _done;
    public bool Indeterminate => _running && !_knowsDone;
    public string ActionLabel => _running ? Loc.T("Running…", "Çalışıyor…") : Loc.T("Run", "Çalıştır");

    /// <summary>At rest: what it does and how long it takes on this PC (measured last time), else the usual range.
    /// Running: the share done and the time left, worked out from how fast it has gone so far.</summary>
    public string Detail
    {
        get
        {
            if (_running)
            {
                var gone = DateTime.Now - _start;
                if (_knowsDone && _done > 0.03)
                {
                    var left = TimeSpan.FromSeconds(gone.TotalSeconds / _done * (1 - _done));
                    return Loc.T($"{_done * 100:0}% · about {Span(left)} left", $"%{_done * 100:0} · yaklaşık {Span(left)} kaldı");
                }
                return _status.Length > 0 ? _status : Loc.T($"Started {Span(gone)} ago", $"{Span(gone)} önce başladı");
            }
            if (_status.Length > 0) return _status;
            var last = Repair.LastTook(Id);
            return Description + " · " + (last is { } t ? Loc.T($"about {Span(t)} on this PC", $"bu bilgisayarda yaklaşık {Span(t)}") : typical);
        }
    }

    static string Span(TimeSpan t) => t.TotalMinutes >= 1.5 ? Loc.T($"{Math.Round(t.TotalMinutes)} min", $"{Math.Round(t.TotalMinutes)} dk")
                                                            : Loc.T($"{Math.Max(1, Math.Round(t.TotalSeconds))} s", $"{Math.Max(1, Math.Round(t.TotalSeconds))} sn");

    public void Begin() { _start = DateTime.Now; _done = 0; _knowsDone = false; _status = ""; Running = true; Changed(nameof(Indeterminate)); }

    public void Report(RepairProgress p)
    {
        if (p.Done is { } d) { _done = d; _knowsDone = true; }
        else if (!_knowsDone) _status = p.Line.Length > 90 ? p.Line[..90] + "…" : p.Line;
        Changed(nameof(Done)); Changed(nameof(Indeterminate)); Changed(nameof(Detail));
    }

    public void Tick() => Changed(nameof(Detail));

    public void End(string result) { _status = result; Running = false; Changed(nameof(Indeterminate)); }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    void Changed(string n) => PropertyChanged?.Invoke(this, new(n));
}

public partial class CarePage : UserControl, IPage
{
    public CarePage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Care", "Bakım");
        Summary.Text = Loc.T("Automatic care and Windows' repair tools.", "Otomatik bakım ve Windows'un onarım araçları.");
        AutoHeader.Text = Loc.T("Automatic", "Otomatik");
        WeeklyTitle.Text = Loc.T("Clean up every week", "Her hafta temizle");
        WeeklyText.Text = Loc.T("Safe clean-up on Sundays at noon. Not on battery.", "Pazar öğlen güvenli temizlik. Pildeyken çalışmaz.");
        WatchTitle.Text = Loc.T("Tell me when something new starts with Windows", "Windows ile yeni bir şey başladığında bana söyle");
        WatchText.Text = Loc.T("A note when a program adds itself to startup.", "Bir program kendini başlangıca eklerse haber verir.");
        StartTitle.Text = Loc.T("Start with Windows", "Windows açılınca başlat");
        StartText.Text = Loc.T("Quietly, as the icon by the clock. No window, no prompt.", "Sessizce, saatin yanındaki simge olarak. Pencere yok, soru yok.");
        TrayTitle.Text = Loc.T("Keep Kestrel by the clock", "Kestrel saatin yanında kalsın");
        TrayText.Text = Loc.T("Closing the window keeps the icon; quit from its menu.", "Pencereyi kapatınca simge kalır; çıkmak için menüsünü kullan.");
        System.Windows.Automation.AutomationProperties.SetName(StartToggle, StartTitle.Text);
        System.Windows.Automation.AutomationProperties.SetName(TrayToggle, TrayTitle.Text);
        CardTitle.Text = Loc.T("Desktop card", "Masaüstü kartı");
        CardText.Text = Loc.T("Memory, free space and more at a glance on your desktop; pick what it shows with its gear.", "Bellek, boş alan ve dahası masaüstünde bir bakışta; neyin görüneceğini kartın dişlisinden seç.");
        System.Windows.Automation.AutomationProperties.SetName(CardToggle, CardTitle.Text);
        AdminTitle.Text = Loc.T("Open as admin without asking", "Yönetici olarak açarken sorma");
        System.Windows.Automation.AutomationProperties.SetName(AdminToggle, AdminTitle.Text);
        RepairHeader.Text = Loc.T("Repair", "Onarım");
        RepairNote.Text = Loc.T("Windows' own repair tools. They run here; you can keep using Kestrel meanwhile.", "Windows'un kendi onarım araçları. Burada çalışır; bu sırada Kestrel'i kullanmaya devam edebilirsin.");
        System.Windows.Automation.AutomationProperties.SetName(Tools, RepairHeader.Text);
        System.Windows.Automation.AutomationProperties.SetName(WeeklyToggle, WeeklyTitle.Text);
        System.Windows.Automation.AutomationProperties.SetName(WatchToggle, WatchTitle.Text);
        SnapshotTitle.Text = Loc.T("Restore point before changes", "Değişiklikten önce geri yükleme noktası");
        SnapshotText.Text = Loc.T("A Windows restore point before Kestrel changes system settings. Once a day at most.", "Kestrel sistem ayarlarını değiştirmeden önce Windows geri yükleme noktası. Günde en fazla bir kez.");
        System.Windows.Automation.AutomationProperties.SetName(SnapshotToggle, SnapshotTitle.Text);

        AboutHeader.Text = Loc.T("About", "Hakkında");
        LookHeader.Text = Loc.T("Appearance", "Görünüm");
        ThemeTitle.Text = Loc.T("Theme", "Tema");
        ThemeText.Text = Loc.T("Light, dark, or the same as Windows.", "Açık, koyu ya da Windows'la aynı.");
        LanguageTitle.Text = Loc.T("Language", "Dil");
        LanguageText.Text = Loc.T("The language of Kestrel's screens.", "Kestrel ekranlarının dili.");
        LanguageRestart.Content = Loc.T("Restart Kestrel to switch", "Değiştirmek için Kestrel'i yeniden başlat");
        _loadingLook = true;
        ThemeChoice.ItemsSource = new[] { Loc.T("Same as Windows", "Windows'la aynı"), Loc.T("Light", "Açık"), Loc.T("Dark", "Koyu") };
        ThemeChoice.SelectedIndex = Array.IndexOf(new[] { "system", "light", "dark" }, Core.Care.Prefs.Theme);
        LanguageChoice.ItemsSource = Languages.Select(c => c == "system" ? Loc.T("Same as Windows", "Windows'la aynı") : Own(c)).ToList();
        LanguageChoice.SelectedIndex = Array.IndexOf(Languages, Core.Care.Prefs.Language);
        System.Windows.Automation.AutomationProperties.SetName(ThemeChoice, ThemeTitle.Text);
        System.Windows.Automation.AutomationProperties.SetName(LanguageChoice, LanguageTitle.Text);
        _loadingLook = false;
        AboutVersion.Text = $"Kestrel {Updates.Current.ToString(3)}";
        AboutText.Text = Loc.T("Free and open source (MIT), provided as is, without warranty. No ads, no tracking.", "Ücretsiz ve açık kaynak (MIT); olduğu gibi, garanti verilmeden sunulur. Reklam yok, takip yok.");
        AutoUpdateText.Text = Loc.T("Tell me when a new version is out (checks at most once a day)", "Yeni sürüm çıkınca haber ver (günde en fazla bir kez bakar)");
        System.Windows.Automation.AutomationProperties.SetName(AutoUpdateToggle, AutoUpdateText.Text);
        AutoUpdateToggle.IsChecked = Updates.AutoCheck;
        CrashText.Text = Loc.T("Send error reports", "Hata raporlarını gönder");
        CrashNote.Text = Loc.T("Off unless you turn it on. When something breaks, the error goes to the developer on its own. Your name and folder paths are removed first.",
                               "Sen açmadıkça kapalı. Bir şey bozulunca hata kendiliğinden geliştiriciye gider. Adın ve klasör yolları önce silinir.");
        System.Windows.Automation.AutomationProperties.SetName(CrashToggle, CrashText.Text);
        CrashToggle.IsChecked = Prefs.CrashReports;
        UpdateButton.Content = Loc.T("Check for updates", "Güncellemeleri denetle");
        SourceButton.Content = Loc.T("Source code", "Kaynak kod");
        FamilyHeader.Text = Loc.T("Also by Malthen", "Malthen'in diğer uygulamaları");
        LupaText.Text = Loc.T("Finds why your PC crashed or froze", "Bilgisayarın neden çöktüğünü ya da donduğunu bulur");
        DuskText.Text = Loc.T("Shut down, sleep or restart on a timer", "Zamanlayıcıyla kapat, uyut ya da yeniden başlat");
        DataButton.Content = Loc.T("Open Kestrel's data folder", "Kestrel veri klasörünü aç");
        Tools.ItemsSource = new List<ToolVm>
        {
            new("restore", "\uE7EF", Loc.T("Create a restore point", "Geri yükleme noktası oluştur"),
                Loc.T("A snapshot of system settings you can go back to", "Geri dönebileceğin bir sistem ayarları anlık görüntüsü"), Loc.T("about a minute", "yaklaşık bir dakika"), true, false),
            new("sfc", "\uE9F5", Loc.T("Check system files", "Sistem dosyalarını denetle"),
                Loc.T("Finds and repairs damaged Windows files", "Bozuk Windows dosyalarını bulur ve onarır"), Loc.T("usually 5–20 min", "genelde 5–20 dk"), true, false),
            new("dism", "\uE90F", Loc.T("Repair the Windows image", "Windows görüntüsünü onar"),
                Loc.T("Replaces damaged Windows parts with clean copies; try it if the check above can't fix something", "Bozulmuş Windows parçalarını temiz kopyalarla değiştirir; üstteki denetim düzeltemezse dene"), Loc.T("usually 10–30 min", "genelde 10–30 dk"), true, false),
            new("components", "\uE74D", Loc.T("Clean up old Windows components", "Eski Windows bileşenlerini temizle"),
                Loc.T("Removes update files that newer ones replaced", "Yerine yenisi kurulmuş eski güncelleme dosyalarını siler"), Loc.T("usually 5–15 min", "genelde 5–15 dk"), true, false),
            new("network", "\uE968", Loc.T("Reset networking", "Ağı sıfırla"),
                Loc.T("Fixes most “connected but no internet” cases; needs a restart", "Çoğu “bağlı ama internet yok” durumunu çözer; sonra yeniden başlatma gerekir"), Loc.T("seconds", "saniyeler"), true, true),
            new("wu", "\uE895", Loc.T("Reset Windows Update", "Windows Update'i sıfırla"),
                Loc.T("For updates that keep failing", "Sürekli hata veren güncellemeler için"), Loc.T("about a minute", "yaklaşık bir dakika"), true, false),
            new("icons", "\uE91B", Loc.T("Rebuild icon cache", "Simge önbelleğini yenile"),
                Loc.T("Fixes blank or wrong icons", "Boş ya da yanlış simgeleri düzeltir"), Loc.T("seconds", "saniyeler"), false, false),
        };
    }

    public void OnShown()
    {
        if (AppData.IsStore)
        {
            // The Store keeps this copy up to date, and admin-without-asking needs a fixed install path.
            if (AdminToggle.Parent is FrameworkElement { Parent: FrameworkElement adminRow }) adminRow.Visibility = Visibility.Collapsed;
            if (AutoUpdateToggle.Parent is FrameworkElement autoRow) autoRow.Visibility = Visibility.Collapsed;
            UpdateButton.Visibility = Visibility.Collapsed;
        }
        bool safe = AdminTask.IsSafeLocation(Environment.ProcessPath);
        AdminToggle.IsChecked = AdminTask.IsOn;
        AdminToggle.IsEnabled = safe;
        AdminText.Text = safe
            ? Loc.T("No Windows prompt at each start. Asks once to set up.", "Her açılışta Windows sorusu yok. Kurmak için bir kez sorar.")
            : Loc.T("Only when installed in Program Files: elsewhere another program could misuse it.", "Yalnız Program Files'a kuruluyken: başka yerde bir program bunu kötüye kullanabilir.");
        WeeklyToggle.IsChecked = Automation.IsOn(Automation.WeeklyTask);
        WatchToggle.IsChecked = Automation.IsOn(Automation.WatchTask);
        SnapshotToggle.IsChecked = RestorePoint.Enabled;
        CardToggle.IsChecked = DesktopCardSetting.IsOn;
        StartToggle.IsChecked = AppPresence.StartsWithWindows;
        TrayToggle.IsChecked = AppPresence.TrayOn;
    }

    void OnCard(object sender, RoutedEventArgs e)
    {
        bool on = CardToggle.IsChecked != true;
        try
        {
            DesktopCardSetting.Turn(on, AppData.LaunchPath);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or IOException)
        {
            Banner.Show(BannerKind.Caution, ex.Message);
        }
        CardToggle.IsChecked = DesktopCardSetting.IsOn;
    }

    public void SetLayout(WidthClass w)
    {
        if (FindGrid(Tools) is { } g) g.Columns = w == WidthClass.Narrow ? 1 : 2;
        else Dispatcher.BeginInvoke(() => { if (FindGrid(Tools) is { } g2) g2.Columns = w == WidthClass.Narrow ? 1 : 2; }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    static UniformGrid? FindGrid(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is UniformGrid u) return u;
            if (FindGrid(c) is { } f) return f;
        }
        return null;
    }

    void OnWeekly(object sender, RoutedEventArgs e) => SetAuto(WeeklyToggle, on => Automation.SetWeekly(on, AppData.LaunchPath),
        Loc.T("Weekly care", "Haftalık bakım"));

    void OnSnapshot(object sender, RoutedEventArgs e)
    {
        RestorePoint.Enabled = SnapshotToggle.IsChecked != true;
        SnapshotToggle.IsChecked = RestorePoint.Enabled;
    }

    void OnWatch(object sender, RoutedEventArgs e) => SetAuto(WatchToggle, on => Automation.SetWatch(on, AppData.LaunchPath),
        Loc.T("Startup watch", "Başlangıç bekçisi"));

    void OnAdminTask(object sender, RoutedEventArgs e)
    {
        bool on = AdminToggle.IsChecked != true;
        if (!Elevation.IsAdmin)
        {
            // Setting it up (or removing it) needs admin once: restart elevated to do it.
            if (Elevation.RestartElevated($"--page care --admin-task {(on ? "on" : "off")}")) Application.Current.Shutdown();
            else Banner.Show(BannerKind.Info, Loc.T("Cancelled.", "İptal edildi."));
            return;
        }
        try
        {
            if (on) AdminTask.Enable(Environment.ProcessPath!); else AdminTask.Disable();
            AdminTask.UserTurnedOff = !on;
            AdminToggle.IsChecked = AdminTask.IsOn;
            Journal.Shared.Add(new ChangeRecord { Title = on ? Loc.T("Open as admin without asking: on", "Yönetici olarak açarken sorma: açık") : Loc.T("Open as admin without asking: off", "Yönetici olarak açarken sorma: kapalı"), Kind = "automation", CanUndo = false });
            Banner.Show(BannerKind.Success, on ? Loc.T("Done. From now on Kestrel opens with admin rights and no prompt.", "Tamam. Kestrel artık soru sormadan yönetici yetkisiyle açılacak.")
                                               : Loc.T("Off. Kestrel opens normally and asks when it needs admin rights.", "Kapalı. Kestrel normal açılır, yönetici yetkisi gerekince sorar."));
        }
        catch (Exception ex) { Banner.Show(BannerKind.Critical, ex.Message); }
    }

    void SetAuto(Kestrel.Controls.Switch box, Action<bool> set, string what)
    {
        bool on = box.IsChecked != true; // the switch asks; it flips only if this succeeds
        try
        {
            set(on);
            box.IsChecked = on;
            Journal.Shared.Add(new ChangeRecord { Title = on ? Loc.T($"{what} turned on", $"{what} açıldı") : Loc.T($"{what} turned off", $"{what} kapatıldı"), Kind = "automation", CanUndo = false });
            Banner.Show(BannerKind.Success, on ? Loc.T($"{what} is on. You'll find it in Task Scheduler as “{(box == WeeklyToggle ? Automation.WeeklyTask : Automation.WatchTask)}”.",
                                                       $"{what} açık. Görev Zamanlayıcı'da “{(box == WeeklyToggle ? Automation.WeeklyTask : Automation.WatchTask)}” olarak görünür.")
                                               : Loc.T($"{what} is off.", $"{what} kapalı."));
        }
        catch (Exception ex)
        {
            Banner.Show(BannerKind.Critical, ex.Message);
        }
    }

    async void OnCheckUpdate(object sender, RoutedEventArgs e)
    {
        if (Kestrel.Core.AppId.IsDev)
        {
            AboutBanner.Show(BannerKind.Success, Loc.T("Development copy: it never updates itself.", "Geliştirme kopyası: kendini güncellemez."));
            return;
        }
        UpdateButton.IsEnabled = false;
        try
        {
            var rel = await Updates.LatestRelease();
            if (rel is null) AboutBanner.Show(BannerKind.Caution, Loc.T("Couldn't reach GitHub. Try again later.", "GitHub'a ulaşılamadı. Sonra yeniden dene."));
            else if (Updates.IsNewer(rel.Version, Updates.Current)) OfferUpdate(AboutBanner, rel);
            else AboutBanner.Show(BannerKind.Success, Loc.T("You have the latest version.", "En son sürümü kullanıyorsun."));
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            AboutBanner.Show(BannerKind.Caution, Loc.T("Couldn't reach GitHub. Check your connection.", "GitHub'a ulaşılamadı. Bağlantını kontrol et."));
        }
        finally { UpdateButton.IsEnabled = true; }
    }

    bool _loadingLook;

    /// <summary>Every setting on this page, for the search box: its title and the row to point at.</summary>
    public IEnumerable<(string Title, Func<FrameworkElement?> Row)> Settings()
    {
        static FrameworkElement? Up(FrameworkElement el) => (el.Parent as FrameworkElement)?.Parent as FrameworkElement; // switch › DockPanel › row
        (TextBlock title, FrameworkElement sw)[] rows =
        [
            (WeeklyTitle, WeeklyToggle), (WatchTitle, WatchToggle), (SnapshotTitle, SnapshotToggle), (StartTitle, StartToggle),
            (TrayTitle, TrayToggle), (CardTitle, CardToggle), (AdminTitle, AdminToggle), (AutoUpdateText, AutoUpdateToggle), (CrashText, CrashToggle),
        ];
        foreach (var (title, sw) in rows)
            if (Up(sw) is { Visibility: Visibility.Visible } && title.Text.Length > 0) { var s = sw; yield return (title.Text, () => Up(s)); }
        yield return (ThemeTitle.Text, () => ThemeRow);
        yield return (LanguageTitle.Text, () => LanguageRow);
    }

    void OnTheme(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingLook || ThemeChoice.SelectedIndex < 0) return;
        var t = new[] { "system", "light", "dark" }[ThemeChoice.SelectedIndex];
        Core.Care.Prefs.Theme = t;
        ((App)Application.Current).SetTheme(t); // live: no restart
    }

    static readonly string[] Languages = ["system", .. Loc.Available];

    /// <summary>A language by its own name: "Deutsch", not "German".</summary>
    static string Own(string code)
    {
        var c = System.Globalization.CultureInfo.GetCultureInfo(code);
        return c.TextInfo.ToTitleCase(c.NativeName);
    }

    void OnLanguage(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingLook || LanguageChoice.SelectedIndex < 0) return;
        var l = Languages[LanguageChoice.SelectedIndex];
        Core.Care.Prefs.Language = l;
        LanguageRestart.Visibility = Loc.Resolve(l) != Loc.Code ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnLanguageRestart(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(AppData.LaunchPath, "--page care") { UseShellExecute = false }); } catch (System.ComponentModel.Win32Exception) { return; }
        App.Quit();
    }

    /// <summary>"Update now": download the installer, run it silently; it restarts Kestrel.</summary>
    public static void OfferUpdate(Banner banner, Updates.Release rel)
    {
        // No published checksum: Kestrel won't run a download it can't check, so the page is offered instead.
        if (rel.SetupUrl is null || rel.Sha256 is null)
        {
            banner.Show(BannerKind.Info, Loc.T($"Kestrel {rel.Version} is available.", $"Kestrel {rel.Version} çıktı."), Loc.T("Open download page", "İndirme sayfasını aç"),
                () => Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true }));
            return;
        }
        banner.Show(BannerKind.Info, Loc.T($"Kestrel {rel.Version} is available. Updating takes a minute; Kestrel restarts by itself.",
                                           $"Kestrel {rel.Version} çıktı. Güncelleme bir dakika sürer; Kestrel kendiliğinden yeniden açılır."),
            Loc.T("Update now", "Şimdi güncelle"), async () =>
            {
                banner.Show(BannerKind.Info, Loc.T("Downloading the update…", "Güncelleme indiriliyor…"));
                try
                {
                    var progress = new Progress<double>(f => banner.Show(BannerKind.Info, Loc.T($"Downloading the update… {f:P0}", $"Güncelleme indiriliyor… %{f * 100:0}")));
                    if (await Updates.InstallAsync(rel, progress)) Application.Current.Shutdown();
                    else banner.Show(BannerKind.Caution, Loc.T("The download didn't match the published file, so it wasn't run. You can get the update from the download page.",
                                                               "İndirilen dosya yayımlanan dosyayla eşleşmedi, bu yüzden çalıştırılmadı. Güncellemeyi indirme sayfasından alabilirsin."),
                        Loc.T("Open download page", "İndirme sayfasını aç"), () => Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true }));
                }
                catch (Exception ex)
                {
                    banner.Show(BannerKind.Critical, Loc.T("The update couldn't be downloaded: ", "Güncelleme indirilemedi: ") + ex.Message);
                }
            });
    }

    void OnCrashReports(object sender, RoutedEventArgs e)
    {
        Prefs.CrashReports = CrashToggle.IsChecked != true;
        CrashToggle.IsChecked = Prefs.CrashReports;
    }

    void OnAutoUpdate(object sender, RoutedEventArgs e)
    {
        Updates.AutoCheck = AutoUpdateToggle.IsChecked != true;
        AutoUpdateToggle.IsChecked = Updates.AutoCheck;
    }

    void OnFamily(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string slug })
            Process.Start(new ProcessStartInfo($"https://malthen.dev/projectdetail/{slug}") { UseShellExecute = true });
    }

    void OnSource(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo($"https://github.com/{Updates.Repo}") { UseShellExecute = true });

    void OnData(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", $"\"{AppData.Dir("")}\"");

    /// <summary>Runs the tool inside Kestrel: its row shows the progress, the time left and, at the end, Windows' own verdict.</summary>
    async void OnTool(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ToolVm t } || t.Running) return;
        if (t.Elevated && !Elevation.IsAdmin)
        {
            Banner.Show(BannerKind.Info, Loc.T($"{t.Title} needs admin rights.", $"{t.Title} için yönetici izni gerekiyor."),
                Loc.T("Restart as admin", "Yönetici olarak yeniden aç"), () => { if (Elevation.RestartElevated("--page care")) App.Quit(); });
            return;
        }
        t.Begin();
        var tick = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        tick.Tick += (_, _) => t.Tick(); // the time left keeps counting even between progress lines
        tick.Start();
        try
        {
            var r = await Repair.Run(t.Id, new Progress<RepairProgress>(t.Report));
            Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Ran: {t.Title}", $"Çalıştırıldı: {t.Title}"), Kind = "tool", CanUndo = false });
            var verdict = r.Message.Length > 0 ? r.Message : r.Ok ? Loc.T("Done.", "Bitti.") : Loc.T("It stopped with an error.", "Bir hatayla durdu.");
            t.End(verdict);
            if (r.Ok && t.Restart) Banner.Show(BannerKind.Success, Loc.T($"{t.Title}: done. Restart your PC to finish.", $"{t.Title}: bitti. Tamamlamak için bilgisayarını yeniden başlat."));
            else if (!r.Ok) Banner.Show(BannerKind.Caution, $"{t.Title}: {verdict}");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            t.End(ex.Message);
            Banner.Show(BannerKind.Critical, $"{t.Title}: {ex.Message}");
        }
        finally { tick.Stop(); }
    }

    void OnStartWithWindows(object sender, RoutedEventArgs e)
    {
        AppPresence.SetStartsWithWindows(StartToggle.IsChecked != true, AppData.LaunchPath);
        StartToggle.IsChecked = AppPresence.StartsWithWindows;
        // Starting to the tray needs the tray.
        if (AppPresence.StartsWithWindows && !AppPresence.TrayOn) { AppPresence.TrayOn = true; TrayToggle.IsChecked = true; EnsureTray(); }
    }

    void OnTray(object sender, RoutedEventArgs e)
    {
        AppPresence.TrayOn = TrayToggle.IsChecked != true;
        TrayToggle.IsChecked = AppPresence.TrayOn;
        if (AppPresence.TrayOn) EnsureTray();
        else
        {
            Tray.Current?.Dispose();
            Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;
            if (AppPresence.StartsWithWindows) { AppPresence.SetStartsWithWindows(false, AppData.LaunchPath); StartToggle.IsChecked = false; }
        }
    }

    static void EnsureTray()
    {
        if (Tray.Current is null) _ = new Tray();
        Application.Current.ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }
}
