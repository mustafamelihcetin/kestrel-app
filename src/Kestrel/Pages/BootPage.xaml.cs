using System.Windows;
using System.Windows.Controls;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Boot;

namespace Kestrel.Pages;

public sealed record CulpritVm(string Friendly, string Sub, double Share, string Cost)
{
    public override string ToString() => $"{Friendly}, {Cost}. {Sub}";
}

public partial class BootPage : UserControl, IPage
{
    bool _busy;

    public BootPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Boot", "Açılış");
        RefreshButton.Content = Loc.T("Check again", "Yeniden kontrol et");
        ChartTitle.Text = Loc.T("How long your PC takes to start", "Bilgisayarının açılması ne kadar sürüyor");
        CulpritHeader.Text = Loc.T("What slowed it down", "Ne yavaşlattı");
        CulpritNote.Text = Loc.T("Programs Windows itself reported as delaying startup, worst first.", "Windows'un açılışı geciktirdi diye bildirdiği programlar, en kötüsü önce.");
        System.Windows.Automation.AutomationProperties.SetName(Culprits, CulpritHeader.Text);
        Chart.FormatValue = v => Format.Seconds(v);
    }

    public void OnShown() => _ = Load(false);
    public void SetLayout(WidthClass w) { }

    async Task Load(bool refresh)
    {
        if (_busy) return;
        _busy = true;
        RefreshButton.IsEnabled = false;
        try
        {
            var r = await SystemState.BootReport(refresh);
            // Boots where the PC sat at the sign-in screen measure waiting, not booting: leave them out.
            int waited = r.Boots.Take(20).Count(b => b.WaitedAtSignIn);
            var boots = r.Measured.Take(20).Reverse().ToList();
            if (boots.Count == 0)
            {
                Summary.Text = waited > 0
                    ? Loc.T("The recent boots waited at the sign-in screen, so their boot time can't be told apart. Sign in right after the next start to measure it.",
                            "Son açılışlarda oturum ekranında beklenmiş, bu yüzden açılış süresi ayırt edilemiyor. Bir sonraki açılışta hemen oturum açarsan ölçülür.")
                    : Loc.T("Windows hasn't recorded a boot yet.", "Windows henüz bir açılış kaydetmemiş.");
                Chart.SetData([], Summary.Text);
                return;
            }
            var avg = BootStats.Median(boots.Select(b => b.TotalMs));
            var last = boots[^1];
            var best = boots.Min(b => b.TotalMs);
            string trend = boots.Count >= 4
                ? (BootStats.Median(boots.TakeLast(3).Select(b => b.TotalMs)) - BootStats.Median(boots.Take(boots.Count - 3).Select(b => b.TotalMs))) switch
                {
                    < -3000 => Loc.T("Getting faster.", "Hızlanıyor."),
                    > 3000 => Loc.T("Getting slower.", "Yavaşlıyor."),
                    _ => Loc.T("Steady.", "Değişmiyor."),
                } : "";
            Summary.Text = Loc.T($"Last boot took {Format.Seconds(last.TotalMs)}. {trend}", $"Son açılış {Format.Seconds(last.TotalMs)} sürdü. {trend}")
                + (waited > 0 ? Loc.T($" {waited} boot(s) where the PC waited at the sign-in screen are left out.", $" Oturum ekranında beklenen {waited} açılış hesaba katılmadı.") : "");
            ChartNote.Text = r.Detailed
                ? Loc.T("Power-on until the desktop is ready, as measured by Windows. Dashed line: typical boot.", "Güç düğmesinden masaüstü hazır olana kadar, Windows'un ölçümüyle. Kesikli çizgi: tipik açılış.")
                : Loc.T("From Windows starting until you signed in. A short wait at the sign-in screen still counts; long waits are left out. Dashed line: typical boot.",
                        "Windows'un başlamasından oturum açana kadar. Oturum ekranında kısa bir bekleme yine sayılır; uzun beklemeler hesaba katılmaz. Kesikli çizgi: tipik açılış.");
            Chart.SetData(boots.Select(b => (b.Time.ToString("d MMM", Loc.Culture), b.TotalMs, b == last)).ToList(),
                Loc.T($"Boot times for the last {boots.Count} starts. Typical {Format.Seconds(avg)}, last {Format.Seconds(last.TotalMs)}.",
                      $"Son {boots.Count} açılışın süreleri. Tipik {Format.Seconds(avg)}, son {Format.Seconds(last.TotalMs)}."),
                reference: avg, cap: avg * 3);

            Figures.Children.Clear();
            void Fig(string label, string value)
            {
                var sp = new StackPanel { Margin = new(0, 0, 40, 0) };
                sp.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("Caption") });
                sp.Children.Add(new TextBlock { Text = value, FontSize = 20, FontWeight = FontWeights.SemiBold });
                Figures.Children.Add(sp);
            }
            Fig(Loc.T("Last", "Son"), Format.Seconds(last.TotalMs));
            Fig(Loc.T("Typical", "Tipik"), Format.Seconds(avg));
            Fig(Loc.T("Best", "En iyi"), Format.Seconds(best));
            if (r.Detailed && last.MainPathMs > 0) Fig(Loc.T("Until sign-in", "Oturum açmaya kadar"), Format.Seconds(last.MainPathMs));

            // Not admin: Windows hides the detailed report. Admin but still no detail: Windows didn't write one
            // for these boots (it skips some, and on some PCs stops for months). Two different things to say.
            if (!r.Detailed && !Elevation.IsAdmin)
                Banner.Show(BannerKind.Info,
                    Loc.T("Windows keeps the detailed boot report (which programs slowed it) where only admins can read it.",
                          "Windows ayrıntılı açılış raporunu (hangi programların yavaşlattığını) yalnız yöneticilerin okuyabildiği yerde tutar."),
                    Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
            else if (!r.Detailed)
                Banner.Show(BannerKind.Info,
                    Loc.T("Windows didn't write its detailed boot report for these boots, so times are measured from start to sign-in and slow programs can't be named.",
                          "Windows bu açılışlar için ayrıntılı açılış raporu yazmamış. Süreler başlangıçtan oturum açmaya kadar ölçüldü; yavaşlatan programlar bu yüzden belirlenemiyor."));
            var rank = r.Ranking().Take(12).ToList();
            double top = rank.Count > 0 ? rank.Max(x => x.AvgMs) : 1;
            Culprits.ItemsSource = rank.Select(x => new CulpritVm(x.Friendly,
                $"{x.Name} · " + Loc.T($"{KindName(x.Kind)} · seen in {x.Count} boot(s)", $"{KindName(x.Kind)} · {x.Count} açılışta görüldü"),
                x.AvgMs / top, "+" + Format.Seconds(x.AvgMs))).ToList();
            CulpritEmpty.Visibility = rank.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CulpritEmpty.Text = r.Detailed
                ? Loc.T("Windows didn't blame any program. Nice.", "Windows hiçbir programı suçlamadı. Güzel.")
                : Elevation.IsAdmin
                    ? Loc.T("Windows hasn't reported slow programs for these boots.", "Windows bu açılışlar için yavaşlatan program bildirmedi.")
                    : Loc.T("Available when Kestrel runs as admin.", "Kestrel yönetici olarak çalışınca görünür.");
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            _busy = false;
        }
    }

    static string KindName(CulpritKind k) => k switch
    {
        CulpritKind.App => Loc.T("app", "uygulama"),
        CulpritKind.Driver => Loc.T("driver", "sürücü"),
        CulpritKind.Service => Loc.T("service", "hizmet"),
        _ => Loc.T("other", "diğer"),
    };

    void OnRefresh(object sender, RoutedEventArgs e) => _ = Load(true);
}
