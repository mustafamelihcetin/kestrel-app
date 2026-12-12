using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Cleanup;
using Kestrel.Core.History;

namespace Kestrel.Pages;

public sealed class TargetVm(CleanTarget t) : INotifyPropertyChanged
{
    public CleanTarget Target { get; } = t;
    public string Name => Target.Name;
    public string Description => Target.Description;
    public CleanAdvice? Advice { get; set; }
    public string AdviceText => NeedsElevation ? Loc.T("Kestrel needs to run as admin to look here.", "Buraya bakmak için Kestrel'in yönetici olarak çalışması gerekiyor.")
                                               : Advice?.Text ?? "";
    public string BadgeText => NeedsElevation ? Loc.T("Admin", "Yönetici") : Advice is null ? "" : CleanupAdvice.Label(Advice.Level);
    public System.Windows.Media.Brush? BadgeBrush => Application.Current.TryFindResource(NeedsElevation ? "TextFillColorSecondaryBrush" : Advice?.Level switch
    {
        AdviceLevel.Safe => "Success",
        AdviceLevel.Mild => "Info",
        AdviceLevel.Permanent => "Caution",
        _ => "TextFillColorSecondaryBrush",
    }) as System.Windows.Media.Brush;
    public Visibility BadgeVisibility => Scanned ? Visibility.Visible : Visibility.Collapsed;
    public bool NeedsElevation => Target.NeedsAdmin && !Elevation.IsAdmin;
    public long Bytes { get; set; }
    public bool Scanned { get; set; }
    public bool Available => Scanned && Bytes > 0 && !NeedsElevation;
    public string SizeText => !Scanned ? "…" : NeedsElevation ? "—" : Bytes == 0 ? Loc.T("Empty", "Boş") : Format.Bytes(Bytes);
    public string AccessibleName => $"{Name}, {SizeText}, {BadgeText}. {AdviceText}";

    bool _selected;
    public bool Selected { get => _selected && Available; set { _selected = value; Changed(); SelectionChanged?.Invoke(); } }

    /// <summary>After a scan: tick what the advice recommends, unless the user already chose.</summary>
    public void SetAdvice(CleanAdvice a, bool userTouched)
    {
        Advice = a;
        if (!userTouched) _selected = a.Preselect;
    }
    public event Action? SelectionChanged;

    public void Refresh() { foreach (var p in new[] { nameof(Bytes), nameof(Available), nameof(SizeText), nameof(Selected), nameof(AccessibleName),
        nameof(AdviceText), nameof(BadgeText), nameof(BadgeBrush), nameof(BadgeVisibility) }) Changed(p); }
    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
}

public sealed record GroupVm(string Name, List<TargetVm> Items);

public partial class CleanupPage : UserControl, IPage
{
    List<TargetVm> _items = [];
    readonly HashSet<string> _touched = [];
    bool _busy, _loaded;
    CancellationTokenSource? _cts;

    public CleanupPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Cleanup", "Temizlik");
        Summary.Text = Loc.T("Only caches and temporary files that programs rebuild. Kestrel ticks what is worth cleaning on this PC.",
                             "Yalnızca programların yeniden oluşturduğu önbellekler ve geçici dosyalar. Kestrel bu bilgisayarda temizlemeye değenleri işaretler.");
        Promise.Text = Loc.T("Your Downloads, Documents, Desktop, Pictures and other files are never touched. Files a program is using are skipped.",
                             "İndirilenler, Belgeler, Masaüstü, Resimler ve diğer dosyalarına asla dokunulmaz. Bir programın kullandığı dosyalar atlanır.");
        RescanButton.Content = Loc.T("Scan again", "Yeniden tara");
        LoadingText.Text = Loc.T("Measuring…", "Ölçülüyor…");
        System.Windows.Automation.AutomationProperties.SetName(Groups, Header.Text);
        Build();
    }

    void Build()
    {
        _items = Rules.All().Select(t => new TargetVm(t)).ToList();
        foreach (var i in _items) i.SelectionChanged += () => { _touched.Add(i.Target.Id); UpdateTotal(); };
        Groups.ItemsSource = _items.GroupBy(i => i.Target.Category).Select(g => new GroupVm(g.Key switch
        {
            CleanCategory.Windows => "Windows",
            CleanCategory.Browsers => Loc.T("Browsers", "Tarayıcılar"),
            CleanCategory.Apps => Loc.T("Apps and games", "Uygulamalar ve oyunlar"),
            _ => Loc.T("Developer tools", "Geliştirici araçları"),
        }, g.ToList())).ToList();
    }

    public void OnShown() { if (!_loaded) { _loaded = true; _ = ScanAll(); } }
    public void SetLayout(WidthClass w) { }

    async Task ScanAll()
    {
        if (_busy) return;
        _busy = true; CleanButton.IsEnabled = RescanButton.IsEnabled = false;
        Loading.Visibility = Visibility.Visible;
        _cts = new CancellationTokenSource();
        foreach (var i in _items) { i.Scanned = false; i.Refresh(); }
        await Task.WhenAll(_items.Select(i => Task.Run(() =>
        {
            var s = CleanupScanner.Scan(i.Target, _cts.Token);
            Dispatcher.Invoke(() =>
            {
                i.Bytes = s.Bytes; i.Scanned = true;
                i.SetAdvice(CleanupAdvice.For(i.Target, s.Bytes), _touched.Contains(i.Target.Id));
                i.Refresh(); UpdateTotal();
            });
        })));
        Loading.Visibility = Visibility.Collapsed;
        _busy = false; RescanButton.IsEnabled = true;
        UpdateTotal();
        if (!Elevation.IsAdmin && _items.Any(i => i.Target.NeedsAdmin))
            Banner.Show(BannerKind.Info, Loc.T("Some Windows folders can only be cleaned as admin.", "Bazı Windows klasörleri yalnız yönetici olarak temizlenebilir."),
                Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
    }

    void UpdateTotal()
    {
        long sel = _items.Where(i => i.Selected).Sum(i => i.Bytes);
        Total.Text = Loc.T($"{Format.Bytes(sel)} selected", $"{Format.Bytes(sel)} seçildi");
        CleanButton.Content = Loc.T($"Clean {Format.Bytes(sel)}", $"{Format.Bytes(sel)} temizle");
        CleanButton.IsEnabled = sel > 0 && !_busy;
    }

    async void OnClean(object sender, RoutedEventArgs e)
    {
        var chosen = _items.Where(i => i.Selected).ToList();
        if (chosen.Count == 0 || _busy) return;
        if (chosen.Any(i => i.Target.IsRecycleBin) &&
            MessageBox.Show(Window.GetWindow(this)!, Loc.T("Empty the Recycle Bin? This can't be undone.", "Geri Dönüşüm Kutusu boşaltılsın mı? Bu geri alınamaz."),
                "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        _busy = true; CleanButton.IsEnabled = RescanButton.IsEnabled = false;
        Loading.Visibility = Visibility.Visible;
        LoadingText.Text = Loc.T("Cleaning…", "Temizleniyor…");
        long freed = 0; int skipped = 0;
        foreach (var i in chosen)
        {
            LoadingText.Text = i.Name;
            var r = await Task.Run(() => CleanupScanner.Clean(i.Target));
            freed += r.FreedBytes; skipped += r.Skipped;
        }
        Journal.Shared.Add(new ChangeRecord
        {
            Title = Loc.T($"Cleaned {Format.Bytes(freed)} ({string.Join(", ", chosen.Select(c => c.Name))})",
                          $"{Format.Bytes(freed)} temizlendi ({string.Join(", ", chosen.Select(c => c.Name))})"),
            Kind = "cleanup", CanUndo = false, Data = { ["bytes"] = freed.ToString() },
        });
        LoadingText.Text = Loc.T("Measuring…", "Ölçülüyor…");
        _busy = false;
        await ScanAll();
        Banner.Show(BannerKind.Success, Loc.T($"Freed {Format.Bytes(freed)}.", $"{Format.Bytes(freed)} yer açıldı.")
            + (skipped > 0 ? Loc.T($" {skipped} files were in use and were left alone.", $" {skipped} dosya kullanımda olduğu için bırakıldı.") : ""));
    }

    void OnRescan(object sender, RoutedEventArgs e) => _ = ScanAll();
}
