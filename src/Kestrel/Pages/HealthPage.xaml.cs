using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Checks;

namespace Kestrel.Pages;

public sealed class HealthVm(HealthItem i)
{
    public HealthItem Item { get; } = i;
    public string Name => Item.Name;
    public string Detail => Item.Detail;
    public string Glyph => Item.State switch
    {
        HealthState.Good => "\uE73E",      // check
        HealthState.Bad => "\uEA39",       // error
        HealthState.Warn => "\uE7BA",      // warning
        HealthState.Info => "\uE946",      // info
        _ => "\uE9CE",                     // unknown
    };
    public Brush? Brush => Application.Current.TryFindResource(Item.State switch
    {
        HealthState.Good => "Success", HealthState.Bad => "Critical", HealthState.Warn => "Caution", HealthState.Info => "Info", _ => "TextFillColorTertiaryBrush",
    }) as Brush;
    public string StateText => Item.State switch
    {
        HealthState.Good => Loc.T("Good", "İyi"), HealthState.Bad => Loc.T("Needs attention now", "Hemen ilgilenilmeli"),
        HealthState.Warn => Loc.T("Worth a look", "Bakmaya değer"), HealthState.Info => Loc.T("Good to know", "Bilmekte yarar var"), _ => Loc.T("Unknown", "Bilinmiyor"),
    };
    public string? ActionText => Item.ActionText;
    public string ActionName => $"{Item.ActionText}: {Item.Name}";
    public Visibility ActionVisibility => Item.ActionTarget is null ? Visibility.Collapsed : Visibility.Visible;
    public override string ToString() => $"{Name}, {StateText}. {Detail}";
}

/// <summary>Is my PC safe, and are my disks well? Read-only checks, each with one sentence and a way to fix it.</summary>
public partial class HealthPage : UserControl, IPage, IRefreshable
{
    bool _loaded, _busy;

    public HealthPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Health", "Sağlık");
        Summary.Text = Loc.T("Is your PC protected, and are your disks well? Kestrel only reads these; fixes open Windows' own settings.",
                             "Bilgisayarın korunuyor mu, disklerin iyi mi? Kestrel bunları yalnız okur; düzeltmeler Windows'un kendi ayarlarını açar.");
        SecurityHeader.Text = Loc.T("Security", "Güvenlik");
        DiskHeader.Text = Loc.T("Disks and battery", "Diskler ve pil");
        RescanButton.Content = Loc.T("Check again", "Yeniden denetle");
        DiskNote.Text = Elevation.IsAdmin ? "" : Loc.T("Wear and temperature are shown when Kestrel runs as admin.", "Yıpranma ve sıcaklık, Kestrel yönetici olarak çalışınca görünür.");
        DiskNote.Visibility = Elevation.IsAdmin ? Visibility.Collapsed : Visibility.Visible;
        System.Windows.Automation.AutomationProperties.SetName(SecurityList, SecurityHeader.Text);
        System.Windows.Automation.AutomationProperties.SetName(DiskList, DiskHeader.Text);
    }

    public void OnShown() { if (!_loaded) { _loaded = true; _ = Load(); } }
    public void SetLayout(WidthClass w) { }
    public void Reload() => _ = Load();

    async Task Load()
    {
        if (_busy) return;
        _busy = true; RescanButton.IsEnabled = false;
        SecurityLoading.Visibility = DiskLoading.Visibility = Visibility.Visible;
        SecurityList.ItemsSource = DiskList.ItemsSource = null;
        var sec = Task.Run(SecurityCheck.Run);
        var disks = Task.Run(() =>
        {
            var l = DiskHistory.Track(DiskHealth.Read()).Select(d => d.Verdict()).ToList();
            if (Battery.Read() is { } b) l.Add(b);
            return l;
        });
        SecurityList.ItemsSource = (await sec).Select(i => new HealthVm(i)).ToList();
        SecurityLoading.Visibility = Visibility.Collapsed;
        var dl = await disks;
        DiskList.ItemsSource = dl.Count > 0 ? dl.Select(i => new HealthVm(i)).ToList()
            : [new HealthVm(new HealthItem(Loc.T("Disks", "Diskler"), HealthState.Unknown, Loc.T("Windows didn't report any disks.", "Windows hiç disk bildirmedi.")))];
        DiskLoading.Visibility = Visibility.Collapsed;
        var all = (await sec).Concat(dl).ToList();
        int bad = all.Count(i => i.State == HealthState.Bad), warn = all.Count(i => i.State == HealthState.Warn);
        if (bad > 0) Banner.Show(BannerKind.Critical, Loc.T($"{bad} thing(s) need attention now.", $"{bad} konu hemen ilgilenilmeli."));
        else if (warn > 0) Banner.Show(BannerKind.Caution, Loc.T($"{warn} thing(s) are worth a look.", $"{warn} konuya bakmaya değer."));
        else if (!Elevation.IsAdmin)
            Banner.Show(BannerKind.Info, Loc.T("Some checks (encryption, disk wear) need admin.", "Bazı denetimler (şifreleme, disk yıpranması) yönetici gerektirir."),
                        Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
        else Banner.Show(BannerKind.Success, Loc.T("All good. Your PC is protected and your disks are well.", "Her şey yolunda. Bilgisayarın korunuyor, disklerin iyi."));
        _busy = false; RescanButton.IsEnabled = true;
    }

    void OnRescan(object sender, RoutedEventArgs e) => _ = Load();

    void OnAction(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: HealthVm { Item.ActionTarget: { } target } }) return;
        try
        {
            if (target == Battery.ReportAction)
            {
                if (Battery.MakeReport() is { } file) Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                else Banner.Show(BannerKind.Caution, Loc.T("Windows couldn't make the battery report.", "Windows pil raporunu oluşturamadı."));
            }
            else if (target.StartsWith("control ")) Process.Start("control.exe", target[8..]);
            else Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { Banner.Show(BannerKind.Critical, ex.Message); }
    }
}
