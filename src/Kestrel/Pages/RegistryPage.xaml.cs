using System.Windows;
using System.Windows.Controls;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.Apps;
using Kestrel.Core.History;

namespace Kestrel.Pages;

public sealed class FindingVm(RegistryFinding f)
{
    public RegistryFinding F { get; } = f;
    public string Title => F.Title;
    public string Evidence => F.Evidence;
    public string Key => F.Value is null ? F.Key : $"{F.Key} › {F.Value}";
    public bool Available => !F.NeedsAdmin || Elevation.IsAdmin;
    public bool Selected { get; set; } = !f.NeedsAdmin || Elevation.IsAdmin;
}

public partial class RegistryPage : UserControl, IPage, IRefreshable
{
    bool _stale;
    List<FindingVm> _items = [];
    bool _loaded;

    public RegistryPage()
    {
        InitializeComponent();
        // Undo in History (or a change on another page) must not leave this page showing the old state.
        Journal.Shared.Changed += () => Dispatcher.BeginInvoke(() => { if (!IsVisible) _stale = true; });
        Header.Text = Loc.T("Registry", "Kayıt defteri");
        Honest.Text = Loc.T("Registry cleaners don't make Windows faster, and Microsoft doesn't support them. Kestrel only removes entries that point to programs that no longer exist — the clutter you see in Settings, “Open with” and Run — and backs each one up first.",
                            "Kayıt defteri temizleyicileri Windows'u hızlandırmaz ve Microsoft bunları desteklemez. Kestrel yalnızca artık var olmayan programları gösteren kayıtları kaldırır — Ayarlar'da, “Birlikte aç”ta ve Çalıştır'da gördüğün kalabalık — ve her birini önce yedekler.");
        System.Windows.Automation.AutomationProperties.SetName(List, Loc.T("Entries to remove", "Kaldırılacak kayıtlar"));
        RescanButton.Content = Loc.T("Scan again", "Yeniden tara");
        EmptyText.Text = Loc.T("Nothing to tidy. Every entry points to something real.", "Temizlenecek bir şey yok.");
    }

    public void Reload() => _ = Load();

    public void OnShown() { if (!_loaded || _stale) { _loaded = true; _stale = false; _ = Load(); } }
    public void SetLayout(WidthClass w) { }

    async Task Load()
    {
        Loading.Visibility = Visibility.Visible;
        FixButton.IsEnabled = false;
        _items = (await Task.Run(() => RegistryCare.Scan())).Select(f => new FindingVm(f)).ToList();
        Loading.Visibility = Visibility.Collapsed;
        List.ItemsSource = _items;
        Empty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Text = _items.Count == 0
            ? Loc.T("The registry is tidy: every entry points to something real.", "Kayıt defteri derli toplu: her kayıt gerçek bir şeyi gösteriyor.")
            : Loc.T($"{_items.Count} entries point to things that are gone", $"{_items.Count} kayıt silinmiş programları gösteriyor");
        int ready = _items.Count(i => i.Available);
        Stats.Set([
            new("\uE7BA", _items.Count.ToString(), Loc.T("broken entries", "boşa duran kayıt"), _items.Count > 0 ? Tone.Caution : Tone.Success),
            new("\uE73E", ready.ToString(), Loc.T("can be fixed now", "şimdi düzeltilebilir"), Tone.Success),
            new("\uE8C8", Loc.T("Backed up", "Yedekli"), Loc.T("every fix saved as .reg", "her değişikliğin önce yedeği alınır"), Tone.Info),
        ]);
        FixButton.Content = Loc.T("Back up and remove selected", "Yedekle ve seçilenleri kaldır");
        FixButton.IsEnabled = _items.Any(i => i.Available);
        if (_items.Any(i => !i.Available) && !Elevation.IsAdmin)
            Banner.Show(BannerKind.Info, Loc.T("Some entries belong to every user and need admin rights.", "Bazı kayıtlar tüm kullanıcılara ait ve yönetici izni gerektiriyor."),
                Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
    }

    async void OnFix(object sender, RoutedEventArgs e)
    {
        var chosen = _items.Where(i => i.Selected && i.Available).Select(i => i.F).ToList();
        if (chosen.Count == 0) return;
        FixButton.IsEnabled = false;
        await Safety.Before(Banner, Loc.T("registry", "kayıt defteri"));
        var (n, failed) = await Task.Run(() => RegistryCare.Fix(chosen, Journal.Shared));
        await Load();
        Banner.Show(failed.Count == 0 ? BannerKind.Success : BannerKind.Caution,
            Loc.T($"Removed {n} entries. Backups are in History, where each can be undone.", $"{n} kayıt kaldırıldı. Yedekler Geçmiş'te; her biri geri alınabilir.")
            + (failed.Count > 0 ? " " + string.Join("; ", failed) : ""),
            Loc.T("Open History", "Geçmişi aç"), () => MainWindow.Current?.Navigate("history"));
    }

    void OnRescan(object sender, RoutedEventArgs e) => _ = Load();
}
