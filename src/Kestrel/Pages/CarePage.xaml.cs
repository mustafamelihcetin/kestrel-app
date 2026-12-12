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

public sealed record ToolVm(string Glyph, string Title, string Description, string Duration, string Command, bool Elevated, bool Restart)
{
    public string ActionLabel => Loc.T("Run", "Çalıştır") + (Elevated && !Elevation.IsAdmin ? " (" + Loc.T("admin", "yönetici") + ")" : "");
}

public partial class CarePage : UserControl, IPage
{
    public CarePage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Care", "Bakım");
        Summary.Text = Loc.T("Set-and-forget care, and Windows' own repair tools in one place.", "Kur ve unut bakımı ve Windows'un kendi onarım araçları tek yerde.");
        AutoHeader.Text = Loc.T("Automatic", "Otomatik");
        WeeklyTitle.Text = Loc.T("Clean up every week", "Her hafta temizle");
        WeeklyText.Text = Loc.T("Sundays at noon (or the next time the PC is on), the safe clean-up runs quietly. Not on battery.",
                                "Pazar öğlen (ya da bilgisayar ilk açıldığında) güvenli temizlik sessizce çalışır. Pildeyken çalışmaz.");
        WatchTitle.Text = Loc.T("Tell me when something new starts with Windows", "Windows ile yeni bir şey başladığında bana söyle");
        WatchText.Text = Loc.T("Two minutes after you sign in, Kestrel checks once and notifies you if a program added itself to startup.",
                               "Oturum açtıktan iki dakika sonra Kestrel bir kez bakar; bir program kendini başlangıca eklediyse bildirir.");
        RepairHeader.Text = Loc.T("Repair", "Onarım");
        RepairNote.Text = Loc.T("These run Windows' own tools in a window so you can watch them work.", "Bunlar Windows'un kendi araçlarını, çalışmalarını izleyebileceğin bir pencerede çalıştırır.");
        System.Windows.Automation.AutomationProperties.SetName(Tools, RepairHeader.Text);
        System.Windows.Automation.AutomationProperties.SetName(WeeklyToggle, WeeklyTitle.Text);
        System.Windows.Automation.AutomationProperties.SetName(WatchToggle, WatchTitle.Text);

        AboutHeader.Text = Loc.T("About", "Hakkında");
        AboutVersion.Text = $"Kestrel {Updates.Current.ToString(3)}";
        AboutText.Text = Loc.T("Free and open source (MIT). No ads, no telemetry. Kestrel only goes online when you press “Check for updates”.",
                               "Ücretsiz ve açık kaynak (MIT). Reklam yok, telemetri yok. Kestrel yalnız “Güncellemeleri denetle”ye basınca internete çıkar.");
        UpdateButton.Content = Loc.T("Check for updates", "Güncellemeleri denetle");
        SourceButton.Content = Loc.T("Source code", "Kaynak kod");
        DataButton.Content = Loc.T("Open Kestrel's data folder", "Kestrel veri klasörünü aç");
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Tools.ItemsSource = new List<ToolVm>
        {
            new("\uE7EF", Loc.T("Create a restore point", "Geri yükleme noktası oluştur"),
                Loc.T("A snapshot of system settings you can roll back to.", "Geri dönebileceğin bir sistem ayarları anlık görüntüsü."),
                Loc.T("About a minute", "Yaklaşık bir dakika"),
                "powershell -NoProfile -Command \"Checkpoint-Computer -Description 'Kestrel' -RestorePointType MODIFY_SETTINGS; Write-Host Done\"", true, false),
            new("\uE9F5", Loc.T("Check system files", "Sistem dosyalarını denetle"),
                Loc.T("SFC finds and repairs damaged Windows files.", "SFC bozuk Windows dosyalarını bulur ve onarır."),
                Loc.T("10–20 minutes", "10–20 dakika"), "sfc /scannow", true, false),
            new("\uE90F", Loc.T("Repair the Windows image", "Windows görüntüsünü onar"),
                Loc.T("DISM downloads fresh copies of damaged components. Run before SFC if SFC can't fix something.", "DISM bozuk bileşenlerin temiz kopyalarını indirir. SFC bir şeyi düzeltemezse önce bunu çalıştır."),
                Loc.T("15–30 minutes", "15–30 dakika"), "DISM /Online /Cleanup-Image /RestoreHealth", true, false),
            new("\uE74D", Loc.T("Clean up old Windows components", "Eski Windows bileşenlerini temizle"),
                Loc.T("Removes superseded update files from the component store.", "Bileşen deposundan yerini yenisine bırakmış güncelleme dosyalarını kaldırır."),
                Loc.T("5–15 minutes", "5–15 dakika"), "DISM /Online /Cleanup-Image /StartComponentCleanup", true, false),
            new("\uE968", Loc.T("Reset networking", "Ağı sıfırla"),
                Loc.T("Flushes DNS and resets Winsock and TCP/IP. Fixes many “connected but no internet” cases. Needs a restart.", "DNS'i temizler, Winsock ve TCP/IP'yi sıfırlar. Çoğu “bağlı ama internet yok” durumunu çözer. Yeniden başlatma gerekir."),
                Loc.T("Seconds", "Saniyeler"), "ipconfig /flushdns & netsh winsock reset & netsh int ip reset", true, true),
            new("\uE895", Loc.T("Reset Windows Update", "Windows Update'i sıfırla"),
                Loc.T("Stops the update services, sets the download cache aside and starts them again. For updates stuck failing.", "Güncelleme servislerini durdurur, indirme önbelleğini kenara alır ve yeniden başlatır. Sürekli başarısız olan güncellemeler için."),
                Loc.T("A minute", "Bir dakika"),
                $"net stop wuauserv & net stop bits & net stop cryptsvc & ren \"{win}\\SoftwareDistribution\" SoftwareDistribution.kestrel-{DateTime.Now:yyyyMMddHHmm} & net start cryptsvc & net start bits & net start wuauserv", true, false),
            new("\uE91B", Loc.T("Rebuild icon cache", "Simge önbelleğini yenile"),
                Loc.T("Fixes blank or wrong icons.", "Boş ya da yanlış simgeleri düzeltir."),
                Loc.T("Seconds", "Saniyeler"), "ie4uinit.exe -show", false, false),
        };
    }

    public void OnShown()
    {
        WeeklyToggle.IsChecked = Automation.IsOn(Automation.WeeklyTask);
        WatchToggle.IsChecked = Automation.IsOn(Automation.WatchTask);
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

    void OnWeekly(object sender, RoutedEventArgs e) => SetAuto(WeeklyToggle, on => Automation.SetWeekly(on, Environment.ProcessPath!),
        Loc.T("Weekly care", "Haftalık bakım"));

    void OnWatch(object sender, RoutedEventArgs e) => SetAuto(WatchToggle, on => Automation.SetWatch(on, Environment.ProcessPath!),
        Loc.T("Startup watch", "Başlangıç bekçisi"));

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
        UpdateButton.IsEnabled = false;
        try
        {
            var (latest, url) = await Updates.Latest();
            if (latest is null) Banner.Show(BannerKind.Caution, Loc.T("Couldn't reach GitHub. Try again later.", "GitHub'a ulaşılamadı. Sonra yeniden dene."));
            else if (Updates.IsNewer(latest, Updates.Current))
                Banner.Show(BannerKind.Info, Loc.T($"Kestrel {latest} is available.", $"Kestrel {latest} çıktı."), Loc.T("Download", "İndir"),
                    () => Process.Start(new ProcessStartInfo(url ?? Updates.ReleasesUrl) { UseShellExecute = true }));
            else Banner.Show(BannerKind.Success, Loc.T("You have the latest version.", "En son sürümü kullanıyorsun."));
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            Banner.Show(BannerKind.Caution, Loc.T("Couldn't reach GitHub. Check your connection.", "GitHub'a ulaşılamadı. Bağlantını kontrol et."));
        }
        finally { UpdateButton.IsEnabled = true; }
    }

    void OnSource(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo($"https://github.com/{Updates.Repo}") { UseShellExecute = true });

    void OnData(object sender, RoutedEventArgs e) => Process.Start("explorer.exe", $"\"{AppData.Dir("")}\"");

    void OnTool(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ToolVm t }) return;
        bool started;
        if (t.Elevated) started = Elevation.RunElevatedConsole(t.Command);
        else
        {
            try { Process.Start(new ProcessStartInfo("cmd.exe", "/c " + t.Command) { CreateNoWindow = true, UseShellExecute = false }); started = true; }
            catch { started = false; }
        }
        if (!started) { Banner.Show(BannerKind.Info, Loc.T("Cancelled.", "İptal edildi.")); return; }
        Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Ran: {t.Title}", $"Çalıştırıldı: {t.Title}"), Kind = "tool", CanUndo = false });
        Banner.Show(BannerKind.Success, t.Restart ? Loc.T($"{t.Title} started. Restart your PC when it finishes.", $"{t.Title} başladı. Bitince bilgisayarını yeniden başlat.")
                                                  : Loc.T($"{t.Title} started in its own window.", $"{t.Title} kendi penceresinde başladı."));
    }
}
