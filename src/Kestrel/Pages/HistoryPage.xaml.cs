using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.History;

namespace Kestrel.Pages;

/// <summary>One click = one group of journal records; shown and undone together.</summary>
public sealed class ChangeVm
{
    public required List<ChangeRecord> Records { get; init; }
    ChangeRecord First => Records[0];
    /// <summary>How many identical permanent runs this row stands for ("Refresh icon cache" ten times = one row).</summary>
    public int Times { get; set; } = 1;
    public string Title => Times > 1 ? $"{First.Title}  ×{Times}" : First.Title;
    public bool Undone => Records.All(r => r.Undone);
    public bool CanUndo => !Undone && Records.Any(r => r.CanUndo && !r.Undone);
    public string Subline => First.Time.ToString("g") + (Undone ? Loc.T(" · undone", " · geri alındı") : !Records.Any(r => r.CanUndo) ? Loc.T(" · permanent", " · kalıcı") : "");
    public string Glyph => Undone ? "\uE7A7" : "\uE73E";
    public Brush? GlyphBrush => Application.Current.TryFindResource(Undone ? "TextFillColorSecondaryBrush" : "Success") as Brush;
    public string UndoLabel => Loc.T("Undo", "Geri al");
    public string UndoName => Loc.T($"Undo: {Title}", $"Geri al: {Title}");
    public Visibility UndoVisibility => CanUndo ? Visibility.Visible : Visibility.Collapsed;
    public override string ToString() => $"{Title}, {Subline}";
}

public partial class HistoryPage : UserControl, IPage
{
    public HistoryPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("History", "Geçmiş");
        UndoAllButton.Content = Loc.T("Undo everything", "Hepsini geri al");
        EmptyText.Text = Loc.T("Every change Kestrel makes shows up here, and each one can be undone.",
                               "Kestrel'in yaptığı her değişiklik burada görünür ve her biri geri alınabilir.");
        System.Windows.Automation.AutomationProperties.SetName(List, Loc.T("Changes", "Değişiklikler"));
        Journal.Shared.Changed += () => Dispatcher.BeginInvoke(Load);
    }

    public void OnShown() => Load();
    public void SetLayout(WidthClass w) { }

    void Load()
    {
        var groups = Journal.Shared.Records
            .GroupBy(r => r.Group ?? r.Id)
            .Select(g => new ChangeVm { Records = g.ToList() })
            .OrderByDescending(v => v.Records[0].Time).ToList();
        // Repeats of the same permanent action in a row say nothing new: one row with a count.
        var merged = new List<ChangeVm>();
        foreach (var g in groups)
        {
            var prev = merged.LastOrDefault();
            if (prev is not null && !g.CanUndo && !prev.CanUndo && prev.Records[0].Title == g.Records[0].Title) prev.Times++;
            else merged.Add(g);
        }
        groups = merged;
        List.ItemsSource = groups;
        Empty.Visibility = groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        int active = groups.Count(g => g.CanUndo);
        UndoAllButton.IsEnabled = active > 0;
        Summary.Text = Loc.T($"{groups.Count} changes · {active} can be undone", $"Kestrel {groups.Count} değişiklik yaptı. {active} tanesini tek tıkla eski hâline döndürebilirsin.");
    }

    void OnUndo(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ChangeVm v }) Run([v]);
    }

    void OnUndoAll(object sender, RoutedEventArgs e)
    {
        var all = (List.ItemsSource as List<ChangeVm>)?.Where(v => v.CanUndo).ToList() ?? [];
        if (all.Count == 0) return;
        var ok = Kestrel.Controls.Dialog.Show(Window.GetWindow(this)!,
            Loc.T($"Put back all {all.Count} changes Kestrel made?", $"Kestrel'in yaptığı {all.Count} değişikliğin hepsi geri alınsın mı?"),
            "Kestrel", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (ok == MessageBoxResult.OK) Run(all);
    }

    void Run(List<ChangeVm> items)
    {
        int done = 0;
        var failed = new List<string>();
        foreach (var v in items) // newest first
        {
            try
            {
                foreach (var r in v.Records.Where(r => !r.Undone && r.CanUndo).Reverse()) Undo.Record(r, Journal.Shared);
                done++;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                failed.Add(v.Title + Loc.T(" (needs admin)", " (yönetici gerekli)"));
            }
            catch (Exception ex) { failed.Add($"{v.Title}: {ex.Message}"); }
        }
        Load();
        if (failed.Count == 0)
            Banner.Show(BannerKind.Success, Loc.T($"Put back {done} change(s).", $"{done} değişiklik geri alındı."));
        else
            Banner.Show(BannerKind.Caution, Loc.T("Some changes could not be undone: ", "Bazı değişiklikler geri alınamadı: ") + string.Join("; ", failed),
                Elevation.IsAdmin ? null : Loc.T("Restart as admin", "Yönetici olarak aç"), Elevation.IsAdmin ? null : () => MainWindow.Current?.RestartAsAdmin());
    }
}
