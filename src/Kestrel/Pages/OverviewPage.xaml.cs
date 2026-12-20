using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Startup;

namespace Kestrel.Pages;

/// <summary>A figure tile. Value and Note can change in place (memory refreshes live while the page is open).</summary>
public sealed class StatVm(string glyph, string label, string value, string note, string page = "overview") : System.ComponentModel.INotifyPropertyChanged
{
    public string Page => page;
    public string Hint => Loc.T($"Open {label}", $"{label}: ayrıntılar");
    string _value = value, _note = note;
    public string Glyph => glyph;
    public string Label => label;
    public string Value { get => _value; set { _value = value; Changed(nameof(Value)); Changed(nameof(Tip)); } }
    public string Note { get => _note; set { _note = value; Changed(nameof(Note)); Changed(nameof(Tip)); } }
    // Gauge, like the desktop card: how full (0..1, or -1 for no bar) and the state colour (Success / Caution / Critical).
    double _fraction = -1; string _tone = "Success";
    public double Fraction { get => _fraction; set { _fraction = value; Changed(nameof(Fraction)); Changed(nameof(BarVisibility)); } }
    public Visibility BarVisibility => _fraction < 0 ? Visibility.Hidden : Visibility.Visible;
    public string Tone { get => _tone; set { _tone = value; Changed(nameof(ToneBrush)); } }
    public Brush ToneBrush => Application.Current.TryFindResource(_tone) as Brush ?? Brushes.Gray;
    public string Tip => $"{label}: {_value}\n{_note}";
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    void Changed(string n) => PropertyChanged?.Invoke(this, new(n));
}

public sealed record TodoVm(string Glyph, Brush? Brush, string Title, string Detail, string? ActionLabel, Action? Action)
{
    public Visibility ActionVisibility => ActionLabel is null ? Visibility.Collapsed : Visibility.Visible;
    public string ActionName => $"{ActionLabel}: {Title}";
    public override string ToString() => $"{Title}. {Detail}";
    public string DismissText => Loc.T("Not now (comes back if this changes)", "Şimdilik gizle (durum değişirse geri gelir)");
    public string DismissName => $"{DismissText}: {Title}";
    /// <summary>Hidden until the suggestion's own wording (its numbers) changes.</summary>
    public string Stamp => Title;
}

/// <summary>Suggestions the user put aside, one title per line.</summary>
static class Dismissed
{
    static string FilePath => AppData.File("dismissed.txt");
    public static HashSet<string> All()
    {
        try { return File.Exists(FilePath) ? File.ReadAllLines(FilePath).ToHashSet() : []; }
        catch (IOException) { return []; }
    }
    public static void Save(IEnumerable<string> set) { try { File.WriteAllLines(FilePath, set); } catch (IOException) { } }
}

public sealed record NewVm(string Name, System.Windows.Media.ImageSource? Icon, string When);

public partial class OverviewPage : UserControl, IPage
{
    bool _busy;
    int _columns = 4;

    /// <summary>The health score, for the rail.</summary>
    public static event Action<int>? ScoreChanged;

    readonly System.Windows.Threading.DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(3) };
    List<TodoVm> _todo = [];

    public OverviewPage()
    {
        InitializeComponent();
        // Memory moves; the tile follows it while the page is on screen.
        _live.Tick += (_, _) => LiveMemory();
        IsVisibleChanged += (_, _) => { if (IsVisible) _live.Start(); else _live.Stop(); };
        WeekHeader.Text = Loc.T("Last 7 days", "Son 7 gün");
        SizeChanged += (_, _) => ApplySide();
        TodoHeader.SizeChanged += (_, _) => ApplySide();
        TodoHeader.IsVisibleChanged += (_, _) => ApplySide();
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
            "Welcome. Kestrel only suggests — nothing changes until you choose. Settings it changes can be undone in History; deleted files can't.",
            "Hoş geldin. Kestrel yalnızca önerir; sen seçmeden hiçbir şey değişmez. Değiştirdiği ayarlar Geçmiş'ten geri alınır; silinen dosyalar geri gelmez."));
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
        // On the figures' grid: four tiles with 12 px gaps above, so the side column is exactly one tile wide and
        // its left edge lines up with the last tile's; the suggestions take the other three.
        double tile = Math.Max(0, (Columns.ActualWidth > 0 ? Columns.ActualWidth : ActualWidth) - 36) / 4;
        SideCol.Width = new GridLength(side ? tile : 0);
        SideGap.Width = new GridLength(side ? 12 : 0);
        Grid.SetColumn(Side, side ? 2 : 0);
        Grid.SetRow(Side, side ? 0 : 1);
        // Beside the list, the side card starts on the list's top edge, not on the "Suggestions" heading above it.
        double head = TodoHeader.Visibility == Visibility.Visible ? TodoHeader.ActualHeight + TodoHeader.Margin.Bottom : 0;
        Side.Margin = new Thickness(0, side ? head : 13, 0, 0);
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
            var lupa = startup.FirstOrDefault(x => x.Name.Contains("Lupa", StringComparison.OrdinalIgnoreCase) && x.ImagePath is { } ip && File.Exists(ip))?.ImagePath;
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
            // Say what the number is and why: out of 100, and what took points off (hover the ring).
            Ring.Caption = Loc.T("out of 100", "/ 100");
            Ring.ToolTip = factors.Count == 0 ? Loc.T("Nothing is taking points off.", "Puanı düşüren bir şey yok.")
                : Loc.T("What takes points off:\n", "Puanı düşürenler:\n") + string.Join("\n", factors.Where(f => f.Penalty > 0)
                    .OrderByDescending(f => f.Penalty).Select(f => $"−{f.Penalty}  {f.Title}"));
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
            var hidden = Dismissed.All();
            var worst = factors.FirstOrDefault(f => f.Severity != Severity.Good && !hidden.Contains(f.Title));
            VerdictDetail.Text = worst is null
                ? Loc.T("Nothing needs your attention. Kestrel keeps an eye on what starts with Windows.", "İlgilenmen gereken bir şey yok. Kestrel Windows ile başlayanlara göz kulak oluyor.")
                : Loc.T($"Biggest win: {worst.Title.ToLowerInvariant()}. {worst.Detail}", $"En büyük kazanç: {worst.Title}. {worst.Detail}");
            // The big button fixes the very thing the sentence above it names (crashes open Events, which says what happened).
            var primary = worst is null ? "startup" : worst.Page ?? (worst.Key == "crashes" ? "events" : "startup");
            TidyButton.Content = primary switch
            {
                "cleanup" => Loc.T("Clean up", "Temizle"),
                "boot" => Loc.T("See what slows boot", "Açılışı yavaşlatanları gör"),
                "memory" => Loc.T("See memory", "Belleği gör"),
                "events" => Loc.T("See what happened", "Ne olduğuna bak"),
                _ => Loc.T("Review startup", "Başlangıcı gözden geçir"),
            };
            TidyButton.Tag = primary;

            var last = boot.LastMeasured;
            Stats.ItemsSource = new[]
            {
                new StatVm("\uE7E8", Loc.T("Last boot", "Son açılış"), last is null ? "—" : Format.Seconds(last.TotalMs),
                    last is null ? Loc.T("No record yet", "Henüz kayıt yok") : last.Time.ToString("g") + (last.Approximate ? Loc.T(" · to sign-in", " · oturum açmaya kadar") : ""), "boot"),
                new StatVm("\uE7B5", Loc.T("Startup apps", "Başlangıç uygulamaları"), appsOn.ToString(),
                    Loc.T($"{startup.Count(e => e.State != EntryState.Enabled)} turned off or delayed", $"{startup.Count(e => e.State != EntryState.Enabled)} kapalı ya da ertelenmiş"), "startup"),
                new StatVm("\uEDA2", Loc.T("Free space", "Boş alan"), size > 0 ? Format.Bytes(free) : "—",
                    size > 0 ? Loc.T($"of {Format.Bytes(size)} on the system drive", $"sistem sürücüsündeki {Format.Bytes(size)} alanın") : "", "cleanup"),
                new StatVm("\uE964", Loc.T("Memory", "Bellek"), mem.Total > 0 ? Loc.T($"{mem.UsedFraction * 100:0}%", $"%{mem.UsedFraction * 100:0}") : "—",
                    Loc.T($"{Format.Bytes((long)mem.Available)} available", $"{Format.Bytes((long)mem.Available)} kullanılabilir"), "memory"),
            };
            {
                var t = (StatVm[])Stats.ItemsSource;
                if (last is not null) { t[0].Fraction = Math.Min(1, last.TotalMs / 60000.0); t[0].Tone = last.TotalMs > 60000 ? "Critical" : last.TotalMs > 30000 ? "Caution" : "Success"; }
                if (startup.Count > 0) { t[1].Fraction = (double)appsOn / startup.Count; t[1].Tone = appsOn > 15 ? "Caution" : "Success"; }
                if (size > 0) { double used = 1 - (double)free / size; t[2].Fraction = used; t[2].Tone = free < 10L << 30 ? "Critical" : used > 0.9 ? "Caution" : "Success"; }
                SetMemoryGauge(t[3], mem);
            }
            _ = Dispatcher.BeginInvoke(() => SetLayout(_columns == 4 ? WidthClass.Wide : _columns == 2 ? WidthClass.Medium : WidthClass.Narrow), System.Windows.Threading.DispatcherPriority.Loaded);

            _todo = factors.Where(f => f.Severity != Severity.Good).Select(f => new TodoVm(
                f.Severity switch { Severity.Bad => "\uEA39", Severity.Warn => "\uE7BA", _ => "\uE946" },
                Application.Current.TryFindResource(f.Severity switch { Severity.Bad => "Critical", Severity.Warn => "Caution", _ => "Info" }) as Brush,
                f.Title, f.Detail,
                f.Page is not null ? Loc.T("Open", "Aç") : f.Key == "crashes" ? (lupa is null ? Loc.T("Get Lupa", "Lupa'yı edin") : Loc.T("Open Lupa", "Lupa'yı aç")) : null,
                f.Page is not null ? () => Go(f.Page, f.Key) : f.Key == "crashes" ? () => OpenLupa(lupa) : null)).ToList();
            ShowTodo();
            _ = FillWeek();
            Stats.Visibility = Actions.Visibility = Visibility.Visible;

            // Only programs: Windows' and Microsoft's own tasks appearing after an update are noise here.
            var byId = startup.ToDictionary(e => e.Id, e => e);
            var fresh = Watch.RecentlyAdded(7)
                .Select(s => byId.TryGetValue(s.Id, out var e) ? (s, e) : (s, null))
                .Where(x => x.e is { } e && e.Trust is not (TrustClass.Windows or TrustClass.Microsoft) && e.Source is not SourceKind.Service and not SourceKind.Driver)
                .ToList();
            // Off Overview: the Startup page lists new entries; here it was one card too many.
            NewCard.Visibility = Visibility.Collapsed;
            NewHeader.Text = Loc.T("New at startup this week", "Bu hafta başlangıca eklenenler");
            NewItems.ItemsSource = fresh.Take(3).Select(x => new NewVm(x.s.Name, Controls.FileIcons.For(x.e!.ImagePath), Ago(x.s.FirstSeen))).ToList();
            NewButton.Content = fresh.Count > 3 ? Loc.T($"See all {fresh.Count} in Startup", $"{fresh.Count} kaydın hepsini Başlangıç'ta gör") : Loc.T("Show in Startup", "Başlangıç'ta göster");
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
        long freed = last is not null && long.TryParse(last.Data.GetValueOrDefault("bytes"), out var b) ? b : 0;
        CleanNote.Text = last is null
            ? Loc.T("No cleanup yet.", "Henüz temizlik yapılmadı.")
            : Loc.T($"Last cleanup {Ago(last.Time)} · freed {Format.Bytes(freed)}", $"Son temizlik {Ago(last.Time)} · {Format.Bytes(freed)} açtı");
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

    /// <summary>Lupa is Kestrel's sibling that explains crashes; open it if installed.</summary>
    static void OpenLupa(string? path) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path ?? "https://github.com/mustafamelihcetin/Lupa") { UseShellExecute = true });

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
    void OnWeek(object sender, RoutedEventArgs e) => Go("events");
    void OnStat(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (sender is FrameworkElement { Tag: string p } && p != "overview") Go(p); }

    void ShowTodo()
    {
        var hidden = Dismissed.All();
        var shown = _todo.Where(t => !hidden.Contains(t.Stamp)).ToList();
        Todo.ItemsSource = shown;
        TodoHeader.Visibility = Todo.Visibility = shown.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ((FrameworkElement)Todo.Parent).Visibility = Todo.Visibility;
        int n = _todo.Count - shown.Count;
        HiddenButton.Content = Loc.T($"Show hidden ({n})", $"Gizlenenleri göster ({n})");
        HiddenButton.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnDismiss(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TodoVm t }) return;
        // Keep only titles that are still current, so the file never grows with stale ones.
        var current = _todo.Select(x => x.Stamp).ToHashSet();
        var set = Dismissed.All().Where(current.Contains).ToHashSet();
        set.Add(t.Stamp);
        Dismissed.Save(set);
        ShowTodo();
    }

    void OnShowHidden(object sender, RoutedEventArgs e) { Dismissed.Save([]); ShowTodo(); }

    void LiveMemory()
    {
        if (Stats.ItemsSource is not StatVm[] { Length: 4 } s || s[3].Value == "—") return;
        var mem = Core.Memory.MemoryInfo.Read();
        if (mem.Total <= 0) return;
        s[3].Value = Loc.T($"{mem.UsedFraction * 100:0}%", $"%{mem.UsedFraction * 100:0}");
        s[3].Note = Loc.T($"{Format.Bytes((long)mem.Available)} available", $"{Format.Bytes((long)mem.Available)} kullanılabilir");        SetMemoryGauge(s[3], mem);
    }

    static void SetMemoryGauge(StatVm m, Core.Memory.MemorySnapshot mem)
    {
        if (mem.Total <= 0) return;
        m.Fraction = mem.UsedFraction;
        m.Tone = mem.Pressure switch { Core.Memory.MemoryPressure.Tight => "Critical", Core.Memory.MemoryPressure.Busy => "Caution", _ => "Success" };
    }

    /// <summary>One line of counts from the Events timeline (crashes, devices dropping off, disk errors, updates).</summary>
    async Task FillWeek()
    {
        var list = await Task.Run(() => Core.Checks.Timeline.Read(7));
        int Count(params Core.Checks.MomentKind[] k) => list.Count(m => k.Contains(m.Kind));
        var facts = new (int N, string Label, string Tone)[]
        {
            (Count(Core.Checks.MomentKind.BlueScreen, Core.Checks.MomentKind.Shutdown), Loc.T("sudden stops", "ani kapanma"), "Critical"),
            (Count(Core.Checks.MomentKind.AppCrash, Core.Checks.MomentKind.AppHang), Loc.T("app crashes", "çökme"), "Caution"),
            (Count(Core.Checks.MomentKind.DiskError, Core.Checks.MomentKind.HardwareError), Loc.T("disk errors", "disk hatası"), "Caution"),
            (Count(Core.Checks.MomentKind.Device), Loc.T("drop-offs", "kopan cihaz"), "Caution"),
            (Count(Core.Checks.MomentKind.Update), Loc.T("updates", "güncelleme"), "Success"),
        };
        WeekFacts.Children.Clear();
        foreach (var f in facts)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 0) }; // a gap, so labels never run into each other
            var num = new TextBlock { Text = f.N.ToString(), FontSize = 24, FontWeight = FontWeights.SemiBold };
            num.SetResourceReference(TextBlock.ForegroundProperty, f.N > 0 ? f.Tone : "TextFillColorSecondaryBrush");
            sp.Children.Add(num);
            sp.Children.Add(new TextBlock { Text = f.Label, Style = (Style)FindResource("Caption"), FontSize = 12, TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = f.Label });
            WeekFacts.Children.Add(sp);
        }
        WeekCard.Visibility = Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(WeekCard, WeekHeader.Text + ": " + string.Join(", ", facts.Select(f => $"{f.N} {f.Label}")));
    }
}
