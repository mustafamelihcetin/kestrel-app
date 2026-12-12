using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.History;
using Kestrel.Core.Tweaks;

namespace Kestrel.Pages;

public sealed class TweakVm(Tweak t) : INotifyPropertyChanged
{
    public Tweak T { get; } = t;
    public string Name => T.Name;
    public string Description => T.Description;
    public bool IsOn { get; private set; }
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
        T.RestartExplorer ? Loc.T("Applies after Explorer restarts", "Explorer yeniden başlayınca geçerli olur") : "",
        T.SignOut ? Loc.T("Applies after you sign out or restart", "Oturumu kapatıp açınca ya da yeniden başlatınca geçerli olur") : "",
    }.Where(s => s.Length > 0));
    public Visibility NotesVisibility => Notes.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

    public void Refresh() { IsOn = T.IsApplied(); Changed(nameof(IsOn)); }
    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    public override string ToString() => $"{Name}, {(IsOn ? Loc.T("on", "açık") : Loc.T("off", "kapalı"))}";
}

public sealed record TweakGroup(string Name, List<TweakVm> Items);

public partial class TweaksPage : UserControl, IPage
{
    List<TweakVm> _items = [];

    public TweaksPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Tweaks", "İnce ayarlar");
        Summary.Text = Loc.T("Plain switches for settings Windows hides. Each one can be switched back exactly as it was.",
                             "Windows'un sakladığı ayarlar için sade anahtarlar. Her biri tam eski hâline döndürülebilir.");
        RecommendedButton.Content = Loc.T("Turn on all recommended", "Önerilenlerin hepsini aç");
        ExplorerButton.Content = Loc.T("Restart Explorer", "Explorer'ı yeniden başlat");
        System.Windows.Automation.AutomationProperties.SetName(Groups, Header.Text);
        _items = Catalog.All().Select(t => new TweakVm(t)).ToList();
        Groups.ItemsSource = _items.GroupBy(i => i.T.Category).Select(g => new TweakGroup(g.Key switch
        {
            TweakCategory.Privacy => Loc.T("Privacy and ads", "Gizlilik ve reklamlar"),
            TweakCategory.Explorer => Loc.T("File Explorer", "Dosya Gezgini"),
            TweakCategory.Performance => Loc.T("Speed", "Hız"),
            TweakCategory.Gaming => Loc.T("Gaming", "Oyun"),
            _ => "Windows Update",
        }, g.ToList())).ToList();
    }

    public void OnShown() { foreach (var i in _items) i.Refresh(); }
    public void SetLayout(WidthClass w) { }

    void OnToggle(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: TweakVm v } cb) return;
        // Keep the one-way binding: SetCurrentValue, never a local value (that would detach it).
        cb.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, v.IsOn);
        try
        {
            if (!v.IsOn)
            {
                v.T.Apply(Journal.Shared);
                After(v, Loc.T($"Turned on: {v.Name}", $"Açıldı: {v.Name}"));
            }
            else if (v.T.AppliedGroup(Journal.Shared) is { } g)
            {
                Undo.Group(g, Journal.Shared);
                After(v, Loc.T($"Put back: {v.Name}", $"Eski hâline döndü: {v.Name}"));
            }
            else
            {
                Banner.Show(BannerKind.Info, Loc.T("This was set outside Kestrel, so Kestrel doesn't know what it was before and leaves it alone.",
                                                   "Bu ayar Kestrel dışında yapılmış; Kestrel önceki değerini bilmediği için dokunmuyor."));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            Banner.Show(BannerKind.Caution, Loc.T("This setting needs admin rights.", "Bu ayar yönetici izni gerektiriyor."),
                Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
        }
        catch (Exception ex) { Banner.Show(BannerKind.Critical, ex.Message); }
    }

    void After(TweakVm v, string message)
    {
        v.Refresh();
        if (v.T.RestartExplorer) ExplorerButton.Visibility = Visibility.Visible;
        Banner.Show(BannerKind.Success, message + (v.T.SignOut ? Loc.T(" Sign out to see it.", " Görmek için oturumu kapatıp aç.") : ""));
    }

    void OnRecommended(object sender, RoutedEventArgs e)
    {
        var todo = _items.Where(i => i.T.Risk == Risk.Recommended && !i.IsOn && i.CanChange).ToList();
        if (todo.Count == 0) { Banner.Show(BannerKind.Info, Loc.T("All recommended settings are already on.", "Önerilen ayarların hepsi zaten açık.")); return; }
        foreach (var v in todo) { v.T.Apply(Journal.Shared); v.Refresh(); }
        if (todo.Any(t => t.T.RestartExplorer)) ExplorerButton.Visibility = Visibility.Visible;
        Banner.Show(BannerKind.Success, Loc.T($"Turned on {todo.Count} recommended settings. Each can be switched back here or in History.",
                                              $"{todo.Count} önerilen ayar açıldı. Her biri burada ya da Geçmiş'te geri alınabilir."));
    }

    void OnRestartExplorer(object sender, RoutedEventArgs e)
    {
        foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch { } }
        // Windows restarts the shell by itself; start it in case it doesn't.
        _ = Task.Delay(1500).ContinueWith(_ => { if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe"); });
        ExplorerButton.Visibility = Visibility.Collapsed;
    }
}
