using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Startup;

namespace Kestrel.Pages;

public sealed record StatVm(string Glyph, string Label, string Value, string Note);

public sealed record TodoVm(string Glyph, Brush? Brush, string Title, string Detail, string? ActionLabel, Action? Action)
{
    public Visibility ActionVisibility => ActionLabel is null ? Visibility.Collapsed : Visibility.Visible;
    public string ActionName => $"{ActionLabel}: {Title}";
    public override string ToString() => $"{Title}. {Detail}";
}

public sealed record NewVm(string Name, System.Windows.Media.ImageSource? Icon, string When);

public partial class OverviewPage : UserControl, IPage
{
    bool _busy;
    int _columns = 4;

    /// <summary>The health score, for the rail.</summary>
    public static event Action<int>? ScoreChanged;

    public OverviewPage()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ApplySide();
        var h = DateTime.Now.Hour;
        Greeting.Text = h < 6 ? Loc.T("Good evening", "İyi akşamlar") : h < 12 ? Loc.T("Good morning", "Günaydın")
            : h < 18 ? Loc.T("Good afternoon", "İyi günler") : Loc.T("Good evening", "İyi akşamlar");
        SubGreeting.Text = Loc.T("Here is how your PC is doing.", "Bilgisayarının durumu burada.");
        TidyButton.Content = Loc.T("Review startup", "Başlangıcı gözden geçir");
        RecheckLabel.Text = Loc.T("Check again", "Yeniden kontrol et");
        Greeting.Text += Loc.T(" · here is how your PC is doing", " · bilgisayarının durumu");
        TodoHeader.Text = Loc.T("Suggestions", "Öneriler");
        System.Windows.Automation.AutomationProperties.SetName(Stats, Loc.T("Key figures", "Temel göstergeler"));
        System.Windows.Automation.AutomationProperties.SetName(Todo, TodoHeader.Text);
        NewButton.Content = Loc.T("Show in Startup", "Başlangıç'ta göster");
    }

    bool _updateChecked;

    public void OnShown()
    {
        _ = Load(false);
        if (!_updateChecked) { _updateChecked = true; if (!Welcome()) _ = CheckUpdate(); }
    }

    /// <summary>Once, on the very first start: three lines on how Kestrel works. Never shown again.</summary>
    bool Welcome()
    {
        var f = AppData.File("welcome.txt");
        if (File.Exists(f) || Environment.GetCommandLineArgs().Contains("--qa")) return false;
        try { File.WriteAllText(f, DateTime.Now.ToString("O")); } catch (IOException) { }
        Banner.Show(BannerKind.Info, Loc.T(
            "Welcome. Kestrel only suggests — nothing changes until you choose, and everything can be undone.",
            "Hoş geldin. Kestrel yalnızca önerir; sen seçmeden hiçbir şey değişmez ve her şey geri alınabilir."));
        return true;
    }

    async Task CheckUpdate()
    {
        if (await Updates.DailyCheck() is { } rel) CarePage.OfferUpdate(Banner, rel);
    }

    public void SetLayout(WidthClass w)
    {
        _columns = w switch { WidthClass.Narrow => 2, _ => 4 };
        ApplySide();
    }

    /// <summary>The side column follows the page's own width, not the window's: it shows whenever both columns fit.</summary>
    void ApplySide()
    {
        bool side = ActualWidth >= 940;
        SideCol.Width = new GridLength(side ? 340 : 0);
        SideGap.Width = new GridLength(side ? 20 : 0);
        Grid.SetColumn(Side, side ? 2 : 0);
        Grid.SetRow(Side, side ? 0 : 1);
        Side.Margin = new Thickness(0, side ? 0 : 12, 0, 0);
        // Figures and the recheck label follow the page's own width too.
        if (FindGrid(Stats) is { } g) g.Columns = ActualWidth < 700 ? 2 : 4;
        RecheckLabel.Visibility = ActualWidth < 760 ? Visibility.Collapsed : Visibility.Visible;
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

    async Task Load(bool refresh)
    {
        if (_busy) return;
        _busy = true;
        Busy(true, Loc.T("Checking your PC…", "Bilgisayarın kontrol ediliyor…"),
                   Loc.T("Looking at what starts with Windows, recent boots and free space. A few seconds.",
                         "Windows ile başlayanlara, son açılışlara ve boş alana bakılıyor. Birkaç saniye."));
        // Skeleton: the four figure cards appear at once with their labels and fill in when the check is done.
        if (Stats.ItemsSource is null)
        {
            string wait = Loc.T("Checking…", "Kontrol ediliyor…");
            Stats.ItemsSource = new[]
            {
                new StatVm("\uE7E8", Loc.T("Last boot", "Son açılış"), "—", wait),
                new StatVm("\uE7B5", Loc.T("Startup apps", "Başlangıç uygulamaları"), "—", wait),
                new StatVm("\uEDA2", Loc.T("Free space", "Boş alan"), "—", wait),
                new StatVm("\uE964", Loc.T("Memory", "Bellek"), "—", wait),
            };
            Stats.Visibility = Visibility.Visible;
            _ = Dispatcher.BeginInvoke(() => SetLayout(_columns == 4 ? WidthClass.Wide : _columns == 2 ? WidthClass.Medium : WidthClass.Narrow), System.Windows.Threading.DispatcherPriority.Loaded);
        }
        try
        {
            var startupTask = SystemState.Startup(refresh);
            var bootTask = SystemState.BootReport(refresh);
            var startup = await startupTask;
            var boot = await bootTask;
            var (free, size) = SystemState.SystemDrive();
            long reclaim = await SystemState.Reclaimable(refresh);
            QuickButton.Content = Loc.T($"Quick clean ({Format.Bytes(reclaim)})", $"Hızlı temizlik ({Format.Bytes(reclaim)})");
            QuickButton.IsEnabled = reclaim > 0;

            var mem = Core.Memory.MemoryInfo.Read();
            int appsOn = SystemState.AppsOn(startup);
            var crashlens = startup.FirstOrDefault(x => x.Name.Contains("Crashlens", StringComparison.OrdinalIgnoreCase) && x.ImagePath is { } ip && File.Exists(ip))?.ImagePath;
            int leftovers = startup.Count(SystemState.IsBroken);
            int suspicious = startup.Count(e => e.Source == SourceKind.ImageHijack || e.Source == SourceKind.AppInit
                || e.Source == SourceKind.Winlogon && e.Data.GetValueOrDefault("default") == "False");
            var (score, factors) = Health.Score(new HealthInput
            {
                LastBootMs = boot.LastMeasured?.TotalMs,
                SystemDriveFree = free, SystemDriveSize = size,
                StartupAppsOn = appsOn, Leftovers = leftovers, Suspicious = suspicious,
                UnexpectedShutdowns30d = boot.UnexpectedShutdowns30d, Reclaimable = reclaim,
                MemoryPressure = mem.Pressure,
            });

            Busy(false);
            Ring.Target = score;
            if (Motion.On) Ring.BeginAnimation(HealthRing.ValueProperty, new System.Windows.Media.Animation.DoubleAnimation(score, TimeSpan.FromMilliseconds(900))
                { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } });
            else Ring.Value = score;
            FillSide(boot);
            var tone = ((System.Windows.Media.SolidColorBrush)FindResource(HealthRing.ToneKey(score))).Color;
            System.Windows.Media.Color A(byte a) => System.Windows.Media.Color.FromArgb(a, tone.R, tone.G, tone.B);
            LightStop.Color = A(0x30); LightMid.Color = A(0x10); LightEnd.Color = A(0x00); // fades to the same hue, never to grey
            if (Motion.On) Light.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, TimeSpan.FromMilliseconds(700)));
            else Light.Opacity = 1;
            ScoreChanged?.Invoke(score);
            Verdict.Text = Health.Verdict(score);
            var worst = factors.FirstOrDefault(f => f.Severity != Severity.Good);
            VerdictDetail.Text = worst is null
                ? Loc.T("Nothing needs your attention. Kestrel keeps an eye on what starts with Windows.", "İlgilenmen gereken bir şey yok. Kestrel Windows ile başlayanlara göz kulak oluyor.")
                : Loc.T($"Biggest win: {worst.Title.ToLowerInvariant()}. {worst.Detail}", $"En büyük kazanç: {worst.Title}. {worst.Detail}");
            var primary = factors.FirstOrDefault(f => f.Severity != Severity.Good && f.Page is not null)?.Page ?? "startup";
            TidyButton.Content = primary switch
            {
                "cleanup" => Loc.T("Clean up", "Temizle"),
                "boot" => Loc.T("See what slows boot", "Açılışı yavaşlatanları gör"),
                "memory" => Loc.T("See memory", "Belleği gör"),
                _ => Loc.T("Review startup", "Başlangıcı gözden geçir"),
            };
            TidyButton.Tag = primary;

            var last = boot.LastMeasured;
            Stats.ItemsSource = new[]
            {
                new StatVm("\uE7E8", Loc.T("Last boot", "Son açılış"), last is null ? "—" : Format.Seconds(last.TotalMs),
                    last is null ? Loc.T("No record yet", "Henüz kayıt yok") : last.Time.ToString("g") + (last.Approximate ? Loc.T(" · to sign-in", " · oturum açmaya kadar") : "")),
                new StatVm("\uE7B5", Loc.T("Startup apps", "Başlangıç uygulamaları"), appsOn.ToString(),
                    Loc.T($"{startup.Count(e => e.State != EntryState.Enabled)} turned off or delayed", $"{startup.Count(e => e.State != EntryState.Enabled)} kapalı ya da ertelenmiş")),
                new StatVm("\uEDA2", Loc.T("Free space", "Boş alan"), size > 0 ? Format.Bytes(free) : "—",
                    size > 0 ? Loc.T($"of {Format.Bytes(size)} on the system drive", $"sistem sürücüsündeki {Format.Bytes(size)} alanın") : ""),
                new StatVm("\uE964", Loc.T("Memory", "Bellek"), mem.Total > 0 ? Loc.T($"{mem.UsedFraction * 100:0}%", $"%{mem.UsedFraction * 100:0}") : "—",
                    Loc.T($"{Format.Bytes((long)mem.Available)} available", $"{Format.Bytes((long)mem.Available)} kullanılabilir")),
            };
            _ = Dispatcher.BeginInvoke(() => SetLayout(_columns == 4 ? WidthClass.Wide : _columns == 2 ? WidthClass.Medium : WidthClass.Narrow), System.Windows.Threading.DispatcherPriority.Loaded);

            Todo.ItemsSource = factors.Where(f => f.Severity != Severity.Good).Select(f => new TodoVm(
                f.Severity switch { Severity.Bad => "\uEA39", Severity.Warn => "\uE7BA", _ => "\uE946" },
                Application.Current.TryFindResource(f.Severity switch { Severity.Bad => "Critical", Severity.Warn => "Caution", _ => "Info" }) as Brush,
                f.Title, f.Detail,
                f.Page is not null ? Loc.T("Open", "Aç") : f.Key == "crashes" ? (crashlens is null ? Loc.T("Get Crashlens", "Crashlens'i edin") : Loc.T("Open Crashlens", "Crashlens'i aç")) : null,
                f.Page is not null ? () => Go(f.Page, f.Key) : f.Key == "crashes" ? () => OpenCrashlens(crashlens) : null)).ToList();
            TodoHeader.Visibility = Todo.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Stats.Visibility = Actions.Visibility = Visibility.Visible;

            // Only programs: Windows' and Microsoft's own tasks appearing after an update are noise here.
            var byId = startup.ToDictionary(e => e.Id, e => e);
            var fresh = Watch.RecentlyAdded(7)
                .Select(s => byId.TryGetValue(s.Id, out var e) ? (s, e) : (s, null))
                .Where(x => x.e is { } e && e.Trust is not (TrustClass.Windows or TrustClass.Microsoft) && e.Source is not SourceKind.Service and not SourceKind.Driver)
                .ToList();
            NewCard.Visibility = fresh.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            NewHeader.Text = Loc.T("New at startup this week", "Bu hafta başlangıca eklenenler");
            NewItems.ItemsSource = fresh.Take(5).Select(x => new NewVm(x.s.Name, Controls.FileIcons.For(x.e!.ImagePath), Ago(x.s.FirstSeen))).ToList();
            NewButton.Content = fresh.Count > 5 ? Loc.T($"See all {fresh.Count} in Startup", $"{fresh.Count} kaydın hepsini Başlangıç'ta gör") : Loc.T("Show in Startup", "Başlangıç'ta göster");
        }
        catch (Exception ex)
        {
            Banner.Show(BannerKind.Critical, ex.Message);
        }
        finally
        {
            if (Ring.IsBusy) Busy(false);
            _busy = false;
        }
    }

    static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        return d.TotalMinutes < 60 ? Loc.T($"{Math.Max(1, (int)d.TotalMinutes)} min ago", $"{Math.Max(1, (int)d.TotalMinutes)} dk önce")
            : d.TotalHours < 24 ? Loc.T($"{(int)d.TotalHours} h ago", $"{(int)d.TotalHours} sa önce")
            : Loc.T($"{(int)d.TotalDays} d ago", $"{(int)d.TotalDays} gün önce");
    }

    /// <summary>The side column: boots over the last weeks and the last cleanup.</summary>
    void FillSide(Core.Boot.BootReport boot)
    {
        var boots = boot.Measured.Take(10).Reverse().ToList();
        BootHeader.Text = Loc.T("Boot time", "Açılış süresi");
        BootNote.Text = boots.Count == 0 ? Loc.T("No measured boot yet.", "Henüz ölçülmüş açılış yok.")
            : Loc.T($"Last {boots.Count} starts · typical {Format.Seconds(Core.Boot.BootStats.Median(boots.Select(x => x.TotalMs)))}", $"Son {boots.Count} açılış · tipik {Format.Seconds(Core.Boot.BootStats.Median(boots.Select(x => x.TotalMs)))}");
        double top = boots.Count == 0 ? 1 : boots.Max(x => x.TotalMs) * 1.25;
        BootChart.SetSeries(boots.Select(x => x.TotalMs / top).ToList());
        var last = Core.History.Journal.Shared.Records.LastOrDefault(r => r.Kind == "cleanup");
        CleanHeader.Text = Loc.T("Last cleanup", "Son temizlik");
        CleanNote.Text = last is null
            ? Loc.T("Not yet. Quick clean takes a few seconds and only touches caches.", "Henüz yok. Hızlı temizlik birkaç saniye sürer ve yalnız önbelleklere dokunur.")
            : Loc.T($"{(DateTime.Now - last.Time).Days} days ago · freed {Format.Bytes(long.TryParse(last.Data.GetValueOrDefault("bytes"), out var b) ? b : 0)}",
                    $"{(DateTime.Now - last.Time).Days} gün önce · {Format.Bytes(long.TryParse(last.Data.GetValueOrDefault("bytes"), out var b2) ? b2 : 0)} açtı");
    }

    /// <summary>The hero card's checking state: spinning ring, a plain sentence, no buttons.</summary>
    void Busy(bool on, string? title = null, string? detail = null)
    {
        Ring.IsBusy = on;
        if (!on) return;
        Verdict.Text = title ?? "";
        VerdictDetail.Text = detail ?? "";
        Actions.Visibility = Visibility.Collapsed;
    }

    static void Go(string page, string? key = null)
    {
        MainWindow.Current?.Navigate(page);
        if (key == "leftovers" || key == "suspicious") StartupPage.Current?.ShowNeedsALook();
    }

    /// <summary>Crashlens is Kestrel's sibling that explains crashes; open it if installed.</summary>
    static void OpenCrashlens(string? path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path ?? "https://github.com/mustafamelihcetin/Crashlens") { UseShellExecute = true });

    void OnTidy(object sender, RoutedEventArgs e) => Go(TidyButton.Tag as string ?? "startup");
    void OnRecheck(object sender, RoutedEventArgs e) => _ = Load(true);

    async void OnQuick(object sender, RoutedEventArgs e)
    {
        QuickButton.IsEnabled = false;
        Busy(true, Loc.T("Cleaning…", "Temizleniyor…"), Loc.T("Temporary files and caches. Files in use are left alone.", "Geçici dosyalar ve önbellekler. Kullanımdaki dosyalar bırakılır."));
        var r = await Task.Run(() => Core.Care.Maintenance.Run(Core.History.Journal.Shared, Loc.T("Quick clean", "Hızlı temizlik")));
        await Load(true);
        Banner.Show(BannerKind.Success, Loc.T($"Freed {Format.Bytes(r.FreedBytes)}.", $"{Format.Bytes(r.FreedBytes)} yer açıldı.")
            + (r.Skipped > 0 ? Loc.T($" {r.Skipped} files in use were left alone.", $" Kullanımdaki {r.Skipped} dosya bırakıldı.") : ""));
    }
    void OnTodo(object sender, RoutedEventArgs e) { if (sender is Button { Tag: TodoVm t }) t.Action?.Invoke(); }
    void OnNew(object sender, RoutedEventArgs e) => Go("startup");
}
