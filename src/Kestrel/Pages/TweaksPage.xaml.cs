using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.History;
using Kestrel.Core.Tweaks;

namespace Kestrel.Pages;

public sealed class TweakVm(Tweak t) : INotifyPropertyChanged
{
    public Tweak T { get; } = t;
    public string Name => T.Name;
    public string Description => T.Description;
    public bool IsOn { get; private set; }
    Border? _tile;
    /// <summary>Category colour and symbol, so a long list can be scanned by eye.</summary>
    public Border Tile => _tile ??= T.Category switch
    {
        TweakCategory.Privacy => StatStrip.Tile("\uEA18", Tone.Success, 32),
        TweakCategory.AI => StatStrip.Tile("\uE99A", Tone.Info, 32),
        TweakCategory.Edge => StatStrip.Tile("\uE774", Tone.Info, 32),
        TweakCategory.Explorer => StatStrip.Tile("\uEC50", Tone.Accent, 32),
        TweakCategory.Performance => StatStrip.Tile("\uE945", Tone.Caution, 32),
        TweakCategory.Gaming => StatStrip.Tile("\uE7FC", Tone.Critical, 32),
        _ => StatStrip.Tile("\uE895", Tone.Neutral, 32),
    };
    public bool CanChange => !T.NeedsAdmin || Elevation.IsAdmin;
    public string RiskText => T.Risk switch
    {
        Risk.Recommended => Loc.T("Recommended", "Önerilir"),
        Risk.Optional => Loc.T("Optional", "İsteğe bağlı"),
        _ => Loc.T("Advanced", "İleri düzey"),
    };
    public Brush? RiskBrush => Application.Current.TryFindResource(T.Risk switch { Risk.Recommended => "Success", Risk.Optional => "Info", _ => "Caution" }) as Brush;
    public string Notes => string.Join(" · ", new[]
    {
        T.NeedsAdmin && !Elevation.IsAdmin ? Loc.T("Needs admin", "Yönetici gerekir") : "",
        T.Restart ? Loc.T("Applies after a restart", "Yeniden başlatınca geçerli olur") : T.SignOut ? Loc.T("Applies after you sign out or restart", "Oturumu kapatıp açınca ya da yeniden başlatınca geçerli olur") : "",
    }.Where(s => s.Length > 0));
    public Visibility NotesVisibility => Notes.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    public void Refresh() { IsOn = T.IsApplied(); Changed(nameof(IsOn)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    public override string ToString() => $"{Name}, {(IsOn ? Loc.T("on", "açık") : Loc.T("off", "kapalı"))}";
}

/// <summary>A section: recommended settings in view, optional and advanced ones behind "More". Nothing is left out.
/// A non-recommended setting that is already on stays in view, so what is changed on this PC is never hidden.</summary>
public sealed class TweakGroup(TweakCategory category, string name, List<TweakVm> items) : INotifyPropertyChanged
{
    bool _expanded;
    public TweakCategory Category => category;

    FrameworkElement? _mark;
    /// <summary>The section's mark. Explorer and Edge show their own icon (as Windows Settings does); the rest a tinted symbol.</summary>
    public FrameworkElement Mark => _mark ??= category switch
    {
        TweakCategory.Explorer when Logo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) is { } i => i,
        TweakCategory.Edge when Logo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe")) is { } i => i,
        TweakCategory.Privacy => StatStrip.Tile("\uEA18", Tone.Success, 28),
        TweakCategory.AI => StatStrip.Tile("\uE99A", Tone.Info, 28),
        TweakCategory.Edge => StatStrip.Tile("\uE774", Tone.Info, 28),
        TweakCategory.Explorer => StatStrip.Tile("\uEC50", Tone.Accent, 28),
        TweakCategory.Performance => StatStrip.Tile("\uE945", Tone.Caution, 28),
        TweakCategory.Gaming => StatStrip.Tile("\uE7FC", Tone.Critical, 28),
        _ => StatStrip.Tile("\uE895", Tone.Accent, 28),
    };

    static Image? Logo(string path) =>
        File.Exists(path) && Kestrel.Controls.FileIcons.For(path) is { } src
            ? new Image { Source = src, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : null;
    public string Name => name;
    public List<TweakVm> Items => items;
    public List<TweakVm> Main { get; } = items.Where(i => i.T.Risk == Risk.Recommended || i.T.IsApplied()).ToList();
    public List<TweakVm> More => items.Except(Main).ToList();
    public bool Expanded { get => _expanded; set { _expanded = value; PropertyChanged?.Invoke(this, new(null)); } }
    public Visibility MoreVisibility => _expanded ? Visibility.Visible : Visibility.Collapsed;
    public Visibility MoreButtonVisibility => More.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string MoreText => _expanded ? Loc.T("Show less", "Daha az göster")
                                        : Loc.T($"{More.Count} more (optional and advanced)", $"{More.Count} ayar daha (isteğe bağlı ve ileri düzey)");
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class TweaksPage : UserControl, IPage
{
    bool _busy;
    List<TweakVm> _items = [];

    public TweaksPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Tweaks", "İnce ayarlar");
        Summary.Text = Loc.T("Settings Windows hides. Each switches back exactly as it was.", "Windows'un gizlediği ayarlar. Her biri tam eski hâline döner.");
        RecommendedButton.Content = Loc.T("Turn on all recommended", "Önerilenlerin hepsini aç");
        StrictButton.Content = Loc.T("Strict privacy…", "Sıkı gizlilik…");
        StrictButton.ToolTip = Loc.T("Recommended settings plus every optional privacy, AI and Edge setting. You see the list first.",
                                     "Önerilenler ve tüm isteğe bağlı gizlilik, yapay zekâ ve Edge ayarları. Önce listeyi görürsün.");
        ExplorerButton.Content = Kestrel.Controls.Shell.ButtonLabel; ExplorerButton.ToolTip = Kestrel.Controls.Shell.ButtonTip;
        System.Windows.Automation.AutomationProperties.SetName(Groups, Header.Text);
        _items = Catalog.All().Select(t => new TweakVm(t)).ToList();
        Groups.ItemsSource = _items.GroupBy(i => i.T.Category).Select(g => new TweakGroup(g.Key, g.Key switch
        {
            TweakCategory.Privacy => Loc.T("Privacy and ads", "Gizlilik ve reklamlar"),
            TweakCategory.AI => Loc.T("Windows AI", "Windows yapay zekâsı"),
            TweakCategory.Edge => "Microsoft Edge",
            TweakCategory.Explorer => Loc.T("File Explorer", "Dosya Gezgini"),
            TweakCategory.Performance => Loc.T("Speed", "Hız"),
            TweakCategory.Gaming => Loc.T("Gaming", "Oyun"),
            _ => "Windows Update",
        }, g.ToList())).ToList();
    }

    void UpdateStats()
    {
        int On(Func<TweakVm, bool> f) => _items.Count(i => f(i) && i.IsOn);
        int All(Func<TweakVm, bool> f) => _items.Count(f);
        bool Priv(TweakVm i) => i.T.Category == TweakCategory.Privacy;
        bool Ai(TweakVm i) => i.T.Category is TweakCategory.AI or TweakCategory.Edge;
        bool Fast(TweakVm i) => i.T.Category is TweakCategory.Performance or TweakCategory.Gaming or TweakCategory.Explorer or TweakCategory.Updates;
        int on = On(_ => true), total = _items.Count;
        Stats.Set([
            new("\uE713", $"{on}/{total}", Loc.T("settings on", "ayar açık"), Tone.Accent, total == 0 ? 0 : (double)on / total, () => Jump(null)),
            new("\uEA18", $"{On(Priv)}/{All(Priv)}", Loc.T("privacy", "gizlilik"), Tone.Success, (double)On(Priv) / Math.Max(1, All(Priv)), () => Jump(TweakCategory.Privacy)),
            new("\uE99A", $"{On(Ai)}/{All(Ai)}", Loc.T("AI and Edge", "yapay zekâ ve Edge"), Tone.Info, (double)On(Ai) / Math.Max(1, All(Ai)), () => Jump(TweakCategory.AI)),
            new("\uE945", $"{On(Fast)}/{All(Fast)}", Loc.T("speed and Explorer", "hız ve Gezgin"), Tone.Caution, (double)On(Fast) / Math.Max(1, All(Fast)), () => Jump(TweakCategory.Explorer)),
        ]);
    }

    public void OnShown()
    {
        foreach (var i in _items) i.Refresh();
        UpdateStats();
        // A big Windows update can quietly put settings back. Kestrel turned these on and they're off again.
        var reset = _items.Where(i => i.CanChange && i.T.WasTurnedBack(Journal.Shared)).ToList();
        if (reset.Count > 0)
            Banner.Show(BannerKind.Caution,
                Loc.T($"Windows turned back {reset.Count} setting(s) you had changed, probably during an update.",
                      $"Windows, değiştirdiğin {reset.Count} ayarı geri çevirmiş; muhtemelen bir güncelleme sırasında."),
                Loc.T("Turn them on again", "Yeniden aç"), async () =>
                {
                    await Safety.Before(Banner, Loc.T("tweaks", "ince ayarlar"));
                    foreach (var v in reset) { v.T.Apply(Journal.Shared); v.Refresh(); }
                    Banner.Show(BannerKind.Success, Loc.T($"Turned {reset.Count} setting(s) back on.", $"{reset.Count} ayar yeniden açıldı."));
                });
    }
    public void SetLayout(WidthClass w) { }

    IEnumerable<TweakGroup> AllGroups => Groups.ItemsSource as IEnumerable<TweakGroup> ?? [];

    /// <summary>A figure tile scrolls its section to the top (the first tile, to the start).</summary>
    void Jump(TweakCategory? c)
    {
        var g = c is null ? AllGroups.FirstOrDefault() : AllGroups.FirstOrDefault(x => x.Category == c) ?? AllGroups.FirstOrDefault();
        if (g is null || Kestrel.Controls.Spotlight.RowFor(Groups, g) is not FrameworkElement el) return;
        var sv = Scroller;
        var y = el.TransformToAncestor(sv).Transform(new Point(0, 0)).Y + sv.VerticalOffset;
        sv.ScrollToVerticalOffset(y);
    }

    /// <summary>From the search box: scroll to that setting and outline it for a moment (opening its "more" part if it is there).</summary>
    public void Spot(string id)
    {
        if (_items.FirstOrDefault(i => i.T.Id == id) is not { } vm) return;
        if (AllGroups.FirstOrDefault(g => g.More.Contains(vm)) is { } g) g.Expanded = true;
        Kestrel.Controls.Spotlight.Show(() => Kestrel.Controls.Spotlight.RowFor(Groups, vm));
    }

    void OnMore(object sender, RoutedEventArgs e) { if (sender is Button { Tag: TweakGroup g }) g.Expanded = !g.Expanded; }

    async void OnToggle(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnToggleCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnToggleCore(object sender, RoutedEventArgs e)
    {
        if (sender is not Kestrel.Controls.Switch { Tag: TweakVm v }) return;
        await Safety.Before(Banner, Loc.T("tweaks", "ince ayarlar"));
        try
        {
            if (!v.IsOn)
            {
                if (v.T.Risk == Risk.Advanced && !Safety.Confirm(this, Loc.T(
                        $"Turn on \"{v.Name}\"?\n\n{v.Description}\n\nThis is an advanced setting. It can be switched back here or in History.",
                        $"\"{v.Name}\" açılsın mı?\n\n{v.Description}\n\nBu ileri düzey bir ayar. Buradan ya da Geçmiş'ten geri alınabilir.")))
                    return;
                v.T.Apply(Journal.Shared);
                After(v, Loc.T($"Turned on: {v.Name}", $"Açıldı: {v.Name}"));
            }
            else if (v.T.AppliedGroup(Journal.Shared) is { } g)
            {
                Undo.Group(g, Journal.Shared);
                // If it was already set that way before Kestrel touched it, "put back" changes
                // nothing; the user asked for off, so go to the Windows default.
                if (v.T.IsApplied()) v.T.ResetToDefault(Journal.Shared);
                After(v, Loc.T($"Turned off: {v.Name}", $"Kapatıldı: {v.Name}"));
            }
            else
            {
                // Set outside Kestrel: go back to Windows' own default (undoable from History).
                v.T.ResetToDefault(Journal.Shared);
                After(v, Loc.T($"Back to the Windows default: {v.Name}", $"Windows varsayılanına döndü: {v.Name}"));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            v.Refresh();
            Safety.Refused(Banner, Loc.T("This setting needs admin rights.", "Bu ayar yönetici izni gerektiriyor."), ex, "Tweak " + v.T.Id);
        }
        catch (Exception ex) { ErrorLog.Write(ex, "Tweak " + v.T.Id); v.Refresh(); Banner.Show(BannerKind.Critical, ex.Message); }
    }

    void After(TweakVm v, string message)
    {
        v.Refresh();
        UpdateStats();
        if (v.T.RestartExplorer) Kestrel.Controls.Shell.SmartRestartSoon(() => ExplorerButton.Visibility = Visibility.Visible);
        Banner.Show(BannerKind.Success, message + (v.T.Restart ? Loc.T(" Restart to apply it.", " Geçerli olması için yeniden başlat.") : (v.T.SignOut ? Loc.T(" Sign out to see it.", " Görmek için oturumu kapatıp aç.") : "")));
    }

    async void OnRecommended(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnRecommendedCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnRecommendedCore(object sender, RoutedEventArgs e)
    {
        var todo = _items.Where(i => i.T.Risk == Risk.Recommended && !i.IsOn && i.CanChange).ToList();
        if (todo.Count == 0) { Banner.Show(BannerKind.Info, Loc.T("All recommended settings are already on.", "Önerilen ayarların hepsi zaten açık.")); return; }
        await Safety.Before(Banner, Loc.T("tweaks", "ince ayarlar"));
        foreach (var v in todo) { v.T.Apply(Journal.Shared); v.Refresh(); }
        UpdateStats();
        if (todo.Any(t => t.T.RestartExplorer)) Kestrel.Controls.Shell.SmartRestartSoon(() => ExplorerButton.Visibility = Visibility.Visible);
        Banner.Show(BannerKind.Success, Loc.T($"Turned on {todo.Count} recommended settings. Each can be switched back here or in History.",
                                              $"{todo.Count} önerilen ayar açıldı. Her biri burada ya da Geçmiş'te geri alınabilir."));
    }

    async void OnStrict(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnStrictCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnStrictCore(object sender, RoutedEventArgs e)
    {
        var todo = _items.Where(i => !i.IsOn && i.CanChange && (i.T.Risk == Risk.Recommended
                       || i.T.Risk == Risk.Optional && i.T.Category is TweakCategory.Privacy or TweakCategory.AI or TweakCategory.Edge)).ToList();
        if (todo.Count == 0) { Banner.Show(BannerKind.Info, Loc.T("Everything in strict privacy is already on.", "Sıkı gizlilikteki her şey zaten açık.")); return; }
        var list = string.Join("\n", todo.Select(t => "• " + t.T.Name));
        if (Kestrel.Controls.Dialog.Show(Window.GetWindow(this), Loc.T($"These {todo.Count} settings will be turned on:\n\n{list}\n\nEach can be switched back later.",
                                                         $"Şu {todo.Count} ayar açılacak:\n\n{list}\n\nHer biri sonra geri alınabilir."),
                            "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await Safety.Before(Banner, Loc.T("tweaks", "ince ayarlar"));
        foreach (var v in todo) { v.T.Apply(Journal.Shared); v.Refresh(); }
        UpdateStats();
        if (todo.Any(t => t.T.RestartExplorer)) Kestrel.Controls.Shell.SmartRestartSoon(() => ExplorerButton.Visibility = Visibility.Visible);
        Banner.Show(BannerKind.Success, Loc.T($"Turned on {todo.Count} settings.", $"{todo.Count} ayar açıldı."));
    }

    void OnRestartExplorer(object sender, RoutedEventArgs e)
    {
        if (Kestrel.Controls.Shell.Busy && Kestrel.Controls.Dialog.Show(Window.GetWindow(this), Kestrel.Controls.Shell.ButtonTip, "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Kestrel.Controls.Shell.Restart();
        ExplorerButton.Visibility = Visibility.Collapsed;
    }
}
