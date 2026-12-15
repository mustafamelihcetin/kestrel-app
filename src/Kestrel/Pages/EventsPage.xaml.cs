using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Core;
using Kestrel.Core.Checks;

namespace Kestrel.Pages;

/// <summary>One line of the timeline: what happened, when, and what it means.</summary>
public sealed class MomentVm(Moment m)
{
    public string Text => m.Text;
    public string? Detail => m.Detail;
    public Visibility DetailVisibility => string.IsNullOrEmpty(m.Detail) ? Visibility.Collapsed : Visibility.Visible;
    public string Clock => m.Time.ToString("HH:mm", Loc.Culture);

    public string Glyph => m.Kind switch
    {
        MomentKind.Shutdown => "", MomentKind.BlueScreen => "", MomentKind.AppCrash or MomentKind.AppHang => "",
        MomentKind.DiskError => "", MomentKind.HardwareError => "", MomentKind.Update => "", _ => "",
    };

    string ToneKey => m.Kind is MomentKind.BlueScreen or MomentKind.Shutdown or MomentKind.HardwareError ? "Critical"
                    : m.Kind is MomentKind.Update ? "Success" : "Caution";
    public Brush? Tone => Application.Current.TryFindResource(ToneKey) as Brush;
    public Brush Soft => new SolidColorBrush(Tone is SolidColorBrush s ? Color.FromArgb(0x26, s.Color.R, s.Color.G, s.Color.B) : Colors.Transparent);
}

public sealed record DayVm(string Title, List<MomentVm> Items);

/// <summary>Performance › Events: the last 30 days in plain words (crashes, blue screens, disk errors, updates), newest first,
/// so "it started acting up after Tuesday" has something to point at.</summary>
public partial class EventsPage : UserControl, IPage, IRefreshable
{
    bool _loaded, _busy;

    public EventsPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Events", "Olaylar");
        RescanButton.Content = Loc.T("Check again", "Yeniden denetle");
        Note.Text = Loc.T("From Windows' own event logs, last 30 days. Defender's daily definition updates are left out.",
                          "Windows'un kendi olay kayıtlarından, son 30 gün. Defender'ın günlük tanım güncellemeleri gösterilmez.");
        System.Windows.Automation.AutomationProperties.SetName(Days, Header.Text);
    }

    public void OnShown() { if (!_loaded) { _loaded = true; _ = Load(); } }
    public void SetLayout(WidthClass w) { }
    public void Reload() => _ = Load();

    async Task Load()
    {
        if (_busy) return;
        _busy = true; RescanButton.IsEnabled = false; Loading.Visibility = Visibility.Visible;
        var list = await Task.Run(() => Timeline.Read());
        Days.ItemsSource = list.OrderByDescending(m => m.Time).GroupBy(m => m.Time.Date)
            .Select(g => new DayVm(DayTitle(g.Key), g.Select(m => new MomentVm(m)).ToList())).ToList();
        int serious = list.Count(m => m.Serious);
        // A blue screen also leaves an "unexpected shutdown" a moment later: count that pair once.
        var blue = list.Where(m => m.Kind == MomentKind.BlueScreen).Select(m => m.Time).ToList();
        int crashes = blue.Count + list.Count(m => m.Kind == MomentKind.Shutdown && !blue.Any(b => Math.Abs((b - m.Time).TotalMinutes) < 15));
        Summary.Text = list.Count == 0 ? Loc.T("Nothing notable in the last 30 days.", "Son 30 günde dikkat çeken bir şey yok.")
            : crashes > 0 ? Loc.T($"The PC stopped unexpectedly {crashes} times in the last 30 days. Look at what happened just before.",
                                  $"Bilgisayar son 30 günde {crashes} kez beklenmedik şekilde durdu. Hemen öncesinde ne olduğuna bak.")
            : serious > 0 ? Loc.T("Some disk or hardware errors showed up; details are below.", "Bazı disk ya da donanım hataları görüldü; ayrıntılar aşağıda.")
            : Loc.T("No serious problems in the last 30 days.", "Son 30 günde ciddi bir sorun yok.");
        Loading.Visibility = Visibility.Collapsed;
        _busy = false; RescanButton.IsEnabled = true;
    }

    static string DayTitle(DateTime d) =>
        d == DateTime.Today ? Loc.T("Today", "Bugün")
        : d == DateTime.Today.AddDays(-1) ? Loc.T("Yesterday", "Dün")
        : d.ToString("d MMMM dddd", Loc.Culture);

    void OnRescan(object sender, RoutedEventArgs e) => _ = Load();
}
