using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Memory;

namespace Kestrel.Pages;

public sealed record ProgramVm(ProcessMemory P, double Share, Need Need)
{
    public string Verdict => Need switch
    {
        Need.InUse => Loc.T("In use · its window is open", "Kullanıyorsun · penceresi açık"),
        // A VPN, a sync client or a password manager also runs windowless from startup: only the user knows. Kestrel says what it sees.
        Need.AtStartup => Loc.T("Starts with Windows · turn it off at startup if you don't use it", "Windows'la kendiliğinden başlıyor · kullanmıyorsan başlangıçta kapatabilirsin"),
        Need.Unneeded => Loc.T("Not needed now · an updater or crash reporter waiting in the background", "Şu an gereksiz · arka planda bekleyen güncelleyici ya da hata raporlayıcı"),
        _ => Loc.T("Background · a tray tool or helper; fine if you know it", "Arka planda · tepsi aracı ya da yardımcı; tanıyorsan sorun yok"),
    };
    public System.Windows.Media.Brush? VerdictBrush => Application.Current.TryFindResource(Need switch { Need.InUse => "Success", Need.Unneeded => "Caution", _ => "TextFillColorSecondaryBrush" }) as System.Windows.Media.Brush;
    /// <summary>Only what is certainly idle goes in the one-click close: updaters and crash reporters.</summary>
    public bool CanGo => Need == Need.Unneeded;
    public Visibility StartupVisibility => Need == Need.AtStartup ? Visibility.Visible : Visibility.Collapsed;
    public string StartupLabel => Loc.T("Turn off at startup", "Başlangıçta kapat");
    public string Friendly => P.Friendly;
    public string Sub => P.Count > 1 ? Loc.T($"{P.Name} · {P.Count} processes", $"{P.Name} · {P.Count} işlem") : P.Name;
    public string Size => Format.Bytes((long)P.Bytes);
    public string CloseLabel => Loc.T("Close", "Kapat");
    public string CloseName => $"{CloseLabel}: {Friendly}";
    public Visibility CloseVisibility => P.HasWindow ? Visibility.Visible : Visibility.Hidden;
    public override string ToString() => $"{Friendly}, {Size}";
}

/// <summary>Honest memory: what's really in use, who uses it, and a standby purge offered only when memory is tight.</summary>
public partial class MemoryPage : UserControl, IPage
{
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(1) };
    List<ProgramVm> _rows = [];
    bool _busy;

    public MemoryPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Memory", "Bellek");
        Summary.Text = Loc.T("What's really available, and which programs are worth their memory.",
                             "Gerçekten kullanılabilir bellek ve hangi programın belleğine değdiği.");
        TopHeader.Text = Loc.T("Using the most memory", "En çok bellek kullananlar");
        System.Windows.Automation.AutomationProperties.SetName(Top, TopHeader.Text);
        System.Windows.Automation.AutomationProperties.SetName(Chart, Loc.T("Memory in use over the last minute", "Son bir dakikada kullanılan bellek"));
        ChartLabel.Text = Loc.T("last minute", "son bir dakika");
        _timer.Tick += (_, _) => _ = Load();
        _live.Tick += (_, _) => { var m = MemoryInfo.Read(); if (m.Total > 0) Chart.Push(m.UsedFraction); };
        Unloaded += (_, _) => { _timer.Stop(); _live.Stop(); };
        Loaded += (_, _) => { _timer.Start(); _live.Start(); };
    }

    public void OnShown() { _ = Load(); _timer.Start(); _live.Start(); }
    public void SetLayout(WidthClass w) { }

    async Task Load()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var m = MemoryInfo.Read();
            var top = await Task.Run(() => MemoryInfo.TopPrograms());
            var startup = await SystemState.Startup();
            var atStartup = startup.Where(x => x.State == Core.Startup.EntryState.Enabled && x.ImagePath is not null)
                .Select(x => x.ImagePath!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Show(m);
            double max = top.Count > 0 ? top.Max(x => (double)x.Bytes) : 1;
            var rows = top.Select(x => new ProgramVm(x, x.Bytes / max, MemoryInfo.Judge(x, atStartup))).ToList();
            _rows = rows;
            Top.ItemsSource = rows;
            var spare = rows.Where(r => r.CanGo).ToList();
            long spareBytes = (long)spare.Sum(r => (decimal)r.P.Bytes);
            FreeButton.Visibility = spare.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            FreeButton.Content = Loc.T($"Close what isn't needed ({Format.Bytes(spareBytes)})", $"Gereksizleri kapat ({Format.Bytes(spareBytes)})");
            TopNote.Text = spare.Count == 0
                ? Loc.T("Everything here is either open or a known background tool.", "Buradakilerin hepsi ya açık ya da bilinen bir arka plan aracı.")
                : Loc.T($"{spare.Count} of these hold {Format.Bytes((long)spare.Sum(r => (decimal)r.P.Bytes))} without being needed right now.",
                        $"Bunların {spare.Count} tanesi şu an gerekmediği hâlde {Format.Bytes((long)spare.Sum(r => (decimal)r.P.Bytes))} tutuyor.");
        }
        finally { _busy = false; }
    }

    void Show(MemorySnapshot m)
    {
        Motion.CountTo(UsedPercent, m.UsedFraction * 100, v => Loc.T($"{v:0}%", $"%{v:0}"));
        var p = m.Pressure;
        var tone = (System.Windows.Media.Brush)FindResource(p switch { MemoryPressure.Tight => "Critical", MemoryPressure.Busy => "Caution", _ => "Success" });
        Verdict.Foreground = tone;
        if (Chart.Stroke != tone) Chart.Stroke = tone;
        Chart.Push(m.UsedFraction);
        Verdict.Text = p switch
        {
            MemoryPressure.Tight => Loc.T("Memory is tight", "Bellek sıkışık"),
            MemoryPressure.Busy => Loc.T("Memory is busy", "Bellek yoğun"),
            _ => Loc.T("Memory is fine", "Bellek rahat"),
        };
        VerdictDetail.Text = p switch
        {
            MemoryPressure.Tight => Loc.T("Windows is short of memory and may slow down. Closing a big program below helps most.",
                                          "Windows'un belleği yetmiyor ve yavaşlayabilir. Aşağıdaki büyük bir programı kapatmak en çok fayda eder."),
            MemoryPressure.Busy => Loc.T("Still enough to work with. If things feel slow, close a program you aren't using.",
                                         "Çalışmak için hâlâ yeterli. Yavaşlık hissedersen kullanmadığın bir programı kapat."),
            _ => Loc.T("Nothing to do. Clearing memory now would only make Windows read files from disk again.",
                       "Yapılacak bir şey yok. Şimdi belleği boşaltmak Windows'un dosyaları diskten yeniden okumasına yol açardı."),
        };
        if (Figures.Children.Count == 0)
            foreach (var label in new[] { Loc.T("In use", "Kullanımda"), Loc.T("Available", "Kullanılabilir"), Loc.T("Total", "Toplam") })
            {
                var sp = new StackPanel { Margin = new(0, 0, 32, 0) };
                sp.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("Caption") });
                sp.Children.Add(new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold });
                Figures.Children.Add(sp);
            }
        TextBlock Fig(int i) => (TextBlock)((StackPanel)Figures.Children[i]).Children[1];
        const double GB = 1024.0 * 1024 * 1024;
        Motion.CountTo(Fig(0), (m.Total - m.Available) / GB, v => $"{v:0.0} GB");
        Motion.CountTo(Fig(1), m.Available / GB, v => $"{v:0.0} GB");
        Motion.CountTo(Fig(2), m.Total / GB, v => $"{v:0.0} GB");

        // The purge is offered only when it can help (see MemoryInfo.PurgeStandby).
        PurgeButton.Visibility = p == MemoryPressure.Tight ? Visibility.Visible : Visibility.Collapsed;
        PurgeButton.Content = Elevation.IsAdmin ? Loc.T("Free the standby cache", "Bekleme önbelleğini boşalt")
                                                : Loc.T("Free the standby cache (admin)", "Bekleme önbelleğini boşalt (yönetici)");
    }

    async void OnPurge(object sender, RoutedEventArgs e)
    {
        if (!Elevation.IsAdmin) { MainWindow.Current?.RestartAsAdmin(); return; }
        PurgeButton.IsEnabled = false;
        try
        {
            var before = MemoryInfo.Read();
            bool ok = await Task.Run(MemoryInfo.PurgeStandby);
            await Task.Delay(500);
            var after = MemoryInfo.Read();
            if (ok) Banner.Show(BannerKind.Success, Loc.T($"Available memory: {Format.Bytes((long)before.Available)} → {Format.Bytes((long)after.Available)}. Windows refills this cache as you work; that's normal.",
                                                         $"Kullanılabilir bellek: {Format.Bytes((long)before.Available)} → {Format.Bytes((long)after.Available)}. Windows bu önbelleği sen çalıştıkça yeniden doldurur; bu normal."));
            else Banner.Show(BannerKind.Caution, Loc.T("Windows didn't allow it this time.", "Windows bu sefer izin vermedi."));
            Show(after);
        }
        finally { PurgeButton.IsEnabled = true; }
    }

    /// <summary>One click instead of picking: ends the idle updaters and the windowless programs that started
    /// themselves, turns those off at startup too (undoable in History), then shows what was really freed.</summary>
    async void OnFree(object sender, RoutedEventArgs e)
    {
        var spare = _rows.Where(r => r.CanGo).ToList();
        if (spare.Count == 0) return;
        var names = string.Join("\n", spare.Select(r => $"•  {r.Friendly} — {r.Size}"));
        var ask = Loc.T($"These will be closed:\n\n{names}\n\nThese are updaters and crash reporters waiting in the background; they start again when they are needed.",
                        $"Şunlar kapatılacak:\n\n{names}\n\nBunlar arka planda bekleyen güncelleyiciler ve hata raporlayıcılar; gerektiğinde kendileri yeniden başlar.");
        if (Kestrel.Controls.Dialog.Show(Window.GetWindow(this), ask, Loc.T("Close what isn't needed", "Gereksizleri kapat"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        FreeButton.IsEnabled = false;
        try
        {
            var before = MemoryInfo.Read();
            var startup = await SystemState.Startup();
            int turnedOff = 0;
            await Task.Run(() =>
            {
                foreach (var r in spare)
                {
                    if (r.Need == Need.AtStartup && r.P.Path is { } path)
                        foreach (var entry in startup.Where(x => x.State == Core.Startup.EntryState.Enabled && string.Equals(x.ImagePath, path, StringComparison.OrdinalIgnoreCase)))
                            try { Core.Startup.StartupActions.Disable(entry, Core.History.Journal.Shared); turnedOff++; }
                            catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException) { }
                    MemoryInfo.End(r.P);
                }
            });
            await Task.Delay(800); // let Windows hand the pages back before measuring
            var after = MemoryInfo.Read();
            long freed = Math.Max(0, (long)after.Available - (long)before.Available);
            Banner.Show(BannerKind.Success, Loc.T($"Freed {Format.Bytes(freed)}.", $"{Format.Bytes(freed)} boşaldı.")
                + (turnedOff > 0 ? Loc.T($" {turnedOff} won't start with Windows any more (undo in History).", $" {turnedOff} tanesi artık Windows'la başlamayacak (Geçmiş'ten geri alınır).") : ""));
            await Load();
        }
        finally { FreeButton.IsEnabled = true; }
    }

    void OnStartupOff(object sender, RoutedEventArgs e) => MainWindow.Current?.Navigate("startup");

    async void OnClose(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ProgramVm vm }) return;
        int asked = MemoryInfo.AskToClose(vm.P);
        Banner.Show(asked > 0 ? BannerKind.Info : BannerKind.Caution, asked > 0
            ? Loc.T($"Asked {vm.Friendly} to close. If it has unsaved work, it will ask you first.", $"{vm.Friendly} programından kapanması istendi. Kaydedilmemiş bir şey varsa önce sana sorar.")
            : Loc.T($"{vm.Friendly} has no window to close. Close it from its own icon (for example, near the clock).", $"{vm.Friendly} programının kapatılacak bir penceresi yok. Kendi simgesinden kapat (örneğin saatin yanından)."));
        await Task.Delay(1500);
        await Load();
    }
}
