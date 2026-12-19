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
    public Visibility AdviceVisibility => string.IsNullOrEmpty(AdviceText) ? Visibility.Collapsed : Visibility.Visible;
    /// <summary>Worth showing up top: something there and Kestrel can reach it.</summary>
    public bool Worthwhile => !Scanned || Bytes > 0 && !NeedsElevation;
    public bool NeedsElevation => Target.NeedsAdmin && !Elevation.IsAdmin;
    public long Bytes { get; set; }
    /// <summary>Files the user unticked in "See files"; never cleaned.</summary>
    public HashSet<string> Keep { get; } = new(StringComparer.OrdinalIgnoreCase);
    public long KeptBytes { get; set; }
    /// <summary>The user opened "See files" and chose; their choice replaces the defaults.</summary>
    public bool Reviewed { get; set; }
    public long Effective => Math.Max(0, Bytes - KeptBytes);
    public string FilesLabel => Keep.Count == 0 ? Loc.T("See files", "Dosyaları gör") : Loc.T($"See files · {Keep.Count} kept", $"Dosyaları gör · {Keep.Count} korunuyor");
    public string FilesName => Loc.T($"See files: {Name}", $"Dosyaları gör: {Name}");
    public Visibility FilesVisibility => Scanned && Bytes > 0 && !NeedsElevation && !Target.IsRecycleBin ? Visibility.Visible : Visibility.Collapsed;
    public bool Scanned { get; set; }
    public bool Available => Scanned && Bytes > 0 && !NeedsElevation;
    public string SizeText => !Scanned ? "…" : NeedsElevation ? "—" : Bytes == 0 ? Loc.T("Empty", "Boş") : Format.Bytes(Effective);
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
    public void Unselect() { _selected = false; Changed(nameof(Selected)); }

    public void Refresh() { foreach (var p in new[] { nameof(Bytes), nameof(Available), nameof(SizeText), nameof(Selected), nameof(AccessibleName),
        nameof(AdviceText), nameof(BadgeText), nameof(BadgeBrush), nameof(BadgeVisibility), nameof(AdviceVisibility),
        nameof(FilesLabel), nameof(FilesVisibility) }) Changed(p); }
    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
}

public sealed record GroupVm(string Name, List<TargetVm> Items);

public partial class CleanupPage : UserControl, IPage, IRefreshable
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
        StorageSenseButton.Content = Loc.T("Windows Storage Sense", "Windows Depolama Algısı");
        StorageSenseButton.ToolTip = Loc.T("Windows' own automatic cleanup, which can run on a schedule.", "Windows'un kendi otomatik temizliği; zamanlanmış çalışabilir.");
        LoadingText.Text = Loc.T("Measuring…", "Ölçülüyor…");
        System.Windows.Automation.AutomationProperties.SetName(Groups, Header.Text);
        System.Windows.Automation.AutomationProperties.SetName(Rest, Loc.T("Nothing to clean right now", "Şu an temizlenecek bir şey yok"));
        Build();
    }

    static string ChoicesFile => AppData.File("cleanup-choices.txt");

    static Dictionary<string, bool> LoadChoices()
    {
        var d = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(ChoicesFile))
                foreach (var line in File.ReadAllLines(ChoicesFile))
                    if (line.Split('=') is [var id, var v] && id.Length > 0) d[id] = v == "1";
        }
        catch (IOException) { }
        return d;
    }

    void SaveChoices()
    {
        try { File.WriteAllLines(ChoicesFile, _items.Where(i => _touched.Contains(i.Target.Id)).Select(i => $"{i.Target.Id}={(i.Selected ? 1 : 0)}")); }
        catch (IOException) { }
    }

    void Build()
    {
        _items = Rules.All().Select(t => new TargetVm(t)).ToList();
        // The user's own ticks and unticks are kept between runs; untouched items follow the advice.
        var saved = LoadChoices();
        foreach (var i in _items)
            if (saved.TryGetValue(i.Target.Id, out bool on)) { i.Selected = on; _touched.Add(i.Target.Id); }
        foreach (var i in _items) i.SelectionChanged += () => { _touched.Add(i.Target.Id); SaveChoices(); UpdateTotal(); };
        Regroup();
    }

    /// <summary>Categories with something to clean first, biggest first; empty and admin-only
    /// items wait in a closed section at the bottom so the list stays short.</summary>
    void Regroup()
    {
        var main = _items.Where(i => i.Worthwhile).ToList();
        var rest = _items.Where(i => !i.Worthwhile).ToList();
        // Two plain groups instead of technical categories: what Kestrel recommends, and the rest.
        var recommended = main.Where(i => !i.Scanned || i.Advice?.Preselect == true).OrderByDescending(i => i.Bytes).ToList();
        var optional = main.Except(recommended).OrderByDescending(i => i.Bytes).ToList();
        var groups = new List<GroupVm>();
        if (recommended.Count > 0) groups.Add(new GroupVm(Loc.T("Recommended", "Önerilen"), recommended));
        if (optional.Count > 0) groups.Add(new GroupVm(Loc.T("If you like", "İstersen"), optional));
        Groups.ItemsSource = groups;
        Rest.ItemsSource = rest;
        RestExpander.Visibility = rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RestExpander.Header = Loc.T($"Nothing to clean right now ({rest.Count})", $"Şu an temizlenecek bir şey yok ({rest.Count})");
    }

    public void OnShown() { if (!_loaded) { _loaded = true; _ = ScanAll(); _ = RemoteRules.RefreshAsync(); _ = Winapp2.RefreshAsync(); } }
    public void SetLayout(WidthClass w) { }
    public void Reload() => _ = ScanAll();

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
            // Until the user has looked, anything that needs a look first (videos, zip copies, folders in use) is kept.
            var unsure = i.Reviewed || s.Bytes == 0 ? null
                : FileGroups.List(i.Target, int.MaxValue, _cts.Token).Where(g => !g.Safe).SelectMany(g => g.Files).Select(f => f.FullName).ToList();
            Dispatcher.Invoke(() =>
            {
                i.Bytes = s.Bytes; i.Scanned = true;
                if (unsure is not null) { i.Keep.Clear(); i.Keep.UnionWith(unsure); }
                i.Keep.RemoveWhere(p => !File.Exists(p));
                i.KeptBytes = i.Keep.Sum(p => { try { return new FileInfo(p).Length; } catch { return 0L; } });
                i.SetAdvice(CleanupAdvice.For(i.Target, s.Bytes), _touched.Contains(i.Target.Id));
                i.Refresh(); UpdateTotal();
            });
        })));
        Loading.Visibility = Visibility.Collapsed;
        Regroup();
        _busy = false; RescanButton.IsEnabled = true;
        UpdateTotal();
        if (!Elevation.IsAdmin && _items.Any(i => i.Target.NeedsAdmin))
            Banner.Show(BannerKind.Info, Loc.T("Some Windows folders can only be cleaned as admin.", "Bazı Windows klasörleri yalnız yönetici olarak temizlenebilir."),
                Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
    }

    double _ringTotal = -1;

    void UpdateTotal()
    {
        long sel = _items.Where(i => i.Selected).Sum(i => i.Effective);
        Total.Text = Loc.T($"{Format.Bytes(sel)} selected", $"{Format.Bytes(sel)} seçildi");
        CleanButton.Content = Loc.T($"Clean {Format.Bytes(sel)}", $"{Format.Bytes(sel)} temizle");
        CleanButton.IsEnabled = sel > 0 && !_busy;
        long found = _items.Sum(i => i.Effective);
        int safe = _items.Count(i => i.Advice?.Level == AdviceLevel.Safe && i.Effective > 0);
        // The same set Quick clean and Overview count (default-on, cleanable without asking for admin): one figure everywhere.
        long safeBytes = _items.Where(i => i.Target.DefaultOn && !i.Target.IsRecycleBin && !i.NeedsElevation).Sum(i => i.Effective);
        if (!_busy)
        {
            Summary.Text = safeBytes > 0
                ? Loc.T($"{Format.Bytes(safeBytes)} can go safely. Programs rebuild these when they need them.", $"{Format.Bytes(safeBytes)} güvenle gidebilir. Programlar gerekince bunları yeniden oluşturur.")
                : Loc.T("Clean already — nothing worth removing.", "Zaten temiz — silmeye değer bir şey yok.");
            Summary.FontSize = 16;
            Summary.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        }
        string[] tones = ["Accent", "Info", "Success", "Caution", "Critical"];
        var byKind = _items.Where(i => i.Selected && i.Effective > 0).GroupBy(i => i.Target.Category).OrderBy(g => g.Key)
            .Select(g => ((double)g.Sum(i => i.Effective), (System.Windows.Media.Brush)FindResource(tones[(int)g.Key % tones.Length]))).ToList();
        if (byKind.Sum(x => x.Item1) != _ringTotal) { _ringTotal = byKind.Sum(x => x.Item1); Ring.Set(byKind); }
        Motion.CountTo(RingValue, sel / 1073741824.0, v => v >= 1 ? $"{v:0.0} GB" : $"{v * 1024:0} MB");
        RingLabel.Text = Loc.T("selected", "seçili");
        Stats.Set([
            new("\uE74D", Format.Bytes(sel), Loc.T("selected", "seçili"), Tone.Accent, found == 0 ? 0 : (double)sel / found),
            new("\uEDA2", Format.Bytes(found), Loc.T("found in total", "toplam bulunan"), Tone.Info),
            new("\uE73E", safe.ToString(), Loc.T("safe to clean", "güvenle temizlenebilir"), Tone.Success),
        ]);
    }

    async void OnClean(object sender, RoutedEventArgs e)
    {
        var chosen = _items.Where(i => i.Selected).ToList();
        if (chosen.Count == 0 || _busy) return;
        if (chosen.Any(i => i.Target.IsRecycleBin) &&
            Kestrel.Controls.Dialog.Show(Window.GetWindow(this)!, Loc.T("Empty the Recycle Bin? This can't be undone.", "Geri Dönüşüm Kutusu boşaltılsın mı? Bu geri alınamaz."),
                "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;

        _busy = true; CleanButton.IsEnabled = RescanButton.IsEnabled = false;
        Loading.Visibility = Visibility.Visible;
        LoadingText.Text = Loc.T("Cleaning…", "Temizleniyor…");
        long freed = 0; int skipped = 0;
        foreach (var i in chosen)
        {
            LoadingText.Text = i.Name;
            var keep = i.Keep.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var r = await Task.Run(() => CleanupScanner.Clean(i.Target, keep));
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

    void OnFiles(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: TargetVm v }) return;
        var w = new FilesWindow(v.Target, v.Keep) { Owner = Window.GetWindow(this) };
        if (w.ShowDialog() != true) return;
        v.Keep.Clear();
        v.Keep.UnionWith(w.Keep);
        v.Reviewed = true;
        v.KeptBytes = v.Keep.Sum(p => { try { return new FileInfo(p).Length; } catch { return 0L; } });
        if (v.Effective == 0 && v.Selected) v.Unselect(); // automatic, so not saved as the user's choice
        v.Refresh();
        UpdateTotal();
    }

    void OnRescan(object sender, RoutedEventArgs e) => _ = ScanAll();

    void OnStorageSense(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true });
}
