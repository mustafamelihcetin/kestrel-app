using System.Windows;
using System.Windows.Media;
using Kestrel.Core;
using Kestrel.Core.Apps;
using Kestrel.Core.History;

namespace Kestrel.Pages;

public sealed class BuiltInVm(BuiltInApp a)
{
    public BuiltInApp App { get; } = a;
    public string Name => App.Name;
    public string Why => App.Why;
    public bool Selected { get; set; } = a.Recommended;
    public string Tag => App.Recommended ? Loc.T("Recommended", "Önerilir") : Loc.T("Optional", "İsteğe bağlı");
    public Brush? TagBrush => Application.Current.TryFindResource(App.Recommended ? "Success" : "Info") as Brush;
    public override string ToString() => $"{Name}, {Tag}";
}

/// <summary>Apps that came with Windows and that many people never use. Removed for this user only; the Store puts any back.</summary>
public partial class BuiltInsWindow : Window
{
    List<BuiltInVm> _items = [];
    public int Removed { get; private set; }

    public BuiltInsWindow()
    {
        InitializeComponent();
        Title = Header.Text = Loc.T("Apps that came with Windows", "Windows'un hazır uygulamaları");
        Sub.Text = Loc.T("Removed only for you, and any of them can be installed again from the Microsoft Store. Nothing Windows needs is on this list.",
                         "Yalnız senin hesabından kaldırılır; hepsi Microsoft Store'dan yeniden yüklenebilir. Windows'un ihtiyaç duyduğu hiçbir şey bu listede yok.");
        RemoveButton.Content = Loc.T("Remove selected", "Seçilenleri kaldır");
        CloseButton.Content = Loc.T("Close", "Kapat");
        System.Windows.Automation.AutomationProperties.SetName(List, Header.Text);
        Loaded += async (_, _) => await Load();
    }

    async Task Load()
    {
        Loading.Visibility = Visibility.Visible; RemoveButton.IsEnabled = false;
        _items = (await Task.Run(BuiltInApps.Installed)).Select(a => new BuiltInVm(a)).OrderByDescending(v => v.App.Recommended).ThenBy(v => v.Name).ToList();
        List.ItemsSource = _items;
        Loading.Visibility = Visibility.Collapsed;
        Empty.Text = Loc.T("None of these apps are installed. Nothing to remove.", "Bu uygulamaların hiçbiri yüklü değil. Kaldırılacak bir şey yok.");
        Empty.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = _items.Count > 0;
    }

    async void OnRemove(object sender, RoutedEventArgs e)
    {
        var chosen = _items.Where(i => i.Selected).Select(i => i.App).ToList();
        if (chosen.Count == 0) return;
        if (!Safety.Confirm(this, Loc.T(
                $"Remove these {chosen.Count} app(s)?\n\n{string.Join("\n", chosen.Select(c => "• " + c.Name))}\n\nKestrel can't undo this; each one can be installed again from the Microsoft Store.",
                $"Bu {chosen.Count} uygulama kaldırılsın mı?\n\n{string.Join("\n", chosen.Select(c => "• " + c.Name))}\n\nKestrel bunu geri alamaz; her biri Microsoft Store'dan yeniden yüklenebilir.")))
            return;
        RemoveButton.IsEnabled = false;
        Status.Text = Loc.T("Removing…", "Kaldırılıyor…");
        var failed = await Task.Run(() => BuiltInApps.Remove(chosen));
        Removed += chosen.Count - failed.Count;
        foreach (var a in chosen.Except(failed))
            Journal.Shared.Add(new ChangeRecord { Title = Loc.T($"Removed {a.Name} (reinstall from the Store)", $"{a.Name} kaldırıldı (Store'dan yeniden yüklenebilir)"), Kind = "uninstall", CanUndo = false });
        Status.Text = failed.Count == 0
            ? Loc.T($"Removed {chosen.Count} app(s).", $"{chosen.Count} uygulama kaldırıldı.")
            : Loc.T($"Removed {chosen.Count - failed.Count}; {failed.Count} couldn't be removed.", $"{chosen.Count - failed.Count} kaldırıldı; {failed.Count} kaldırılamadı.");
        await Load();
    }

    void OnClose(object sender, RoutedEventArgs e) => Close();
}
