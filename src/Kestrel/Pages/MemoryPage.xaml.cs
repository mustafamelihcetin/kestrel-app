using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Memory;

namespace Kestrel.Pages;

public sealed record ProgramVm(ProcessMemory P, double Share)
{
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
    bool _busy;

    public MemoryPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Memory", "Bellek");
        Summary.Text = Loc.T("Windows keeps unused memory filled with a cache it gives back the moment a program asks, so “almost full” is usually fine. Kestrel looks at what's really available.",
                             "Windows boş belleği, bir program isteyince anında geri verdiği bir önbellekle doldurur; bu yüzden “neredeyse dolu” genelde sorun değildir. Kestrel gerçekten kullanılabilir olana bakar.");
        TopHeader.Text = Loc.T("Using the most memory", "En çok bellek kullananlar");
        TopNote.Text = Loc.T("Close asks the program to close like its X button does, so it can offer to save. Windows' own processes aren't listed.",
                             "Kapat, programdan X düğmesindeki gibi kapanmasını ister; böylece kaydetmeyi önerebilir. Windows'un kendi işlemleri listelenmez.");
        System.Windows.Automation.AutomationProperties.SetName(Top, TopHeader.Text);
        System.Windows.Automation.AutomationProperties.SetName(UsedBar, Loc.T("Memory in use", "Kullanılan bellek"));
        _timer.Tick += (_, _) => _ = Load();
        Unloaded += (_, _) => _timer.Stop();
        Loaded += (_, _) => _timer.Start();
    }

    public void OnShown() { _ = Load(); _timer.Start(); }
    public void SetLayout(WidthClass w) { }

    async Task Load()
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var m = MemoryInfo.Read();
            var top = await Task.Run(() => MemoryInfo.TopPrograms());
            Show(m);
            double max = top.Count > 0 ? top.Max(x => (double)x.Bytes) : 1;
            Top.ItemsSource = top.Select(x => new ProgramVm(x, x.Bytes / max)).ToList();
        }
        finally { _busy = false; }
    }

    void Show(MemorySnapshot m)
    {
        UsedBar.Value = m.UsedFraction;
        UsedPercent.Text = Loc.T($"{m.UsedFraction * 100:0}%", $"%{m.UsedFraction * 100:0}");
        var p = m.Pressure;
        UsedBar.Foreground = (System.Windows.Media.Brush)FindResource(p switch { MemoryPressure.Tight => "Critical", MemoryPressure.Busy => "Caution", _ => "Success" });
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
        Figures.Children.Clear();
        void Fig(string label, string value)
        {
            var sp = new StackPanel { Margin = new(0, 0, 40, 0) };
            sp.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("Caption") });
            sp.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeights.SemiBold });
            Figures.Children.Add(sp);
        }
        Fig(Loc.T("In use", "Kullanımda"), Format.Bytes((long)(m.Total - m.Available)));
        Fig(Loc.T("Available", "Kullanılabilir"), Format.Bytes((long)m.Available));
        Fig(Loc.T("Total", "Toplam"), Format.Bytes((long)m.Total));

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
