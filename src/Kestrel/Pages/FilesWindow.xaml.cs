using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Cleanup;

namespace Kestrel.Pages;

public sealed class FileVm(FileInfo f, bool selected) : INotifyPropertyChanged
{
    public FileInfo File { get; } = f;
    public string Name => File.Name;
    public string Folder => File.DirectoryName ?? "";
    public string When => File.LastWriteTime.ToString("d");
    public string SizeText => Format.Bytes(File.Length);
    bool _sel = selected;
    public bool Selected { get => _sel; set { _sel = value; PropertyChanged?.Invoke(this, new(nameof(Selected))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    public override string ToString() => $"{Name}, {SizeText}, {(Selected ? Loc.T("will be cleaned", "temizlenecek") : Loc.T("kept", "korunacak"))}";
}

public sealed class FileGroupVm(FileGroup g, List<FileVm> files) : INotifyPropertyChanged
{
    const int Cap = 200;
    public FileGroup Group { get; } = g;
    public List<FileVm> Files { get; } = files;
    public string Label => Group.Label;
    public string Advice => Group.Advice;
    public string Folder => Group.Folder;
    public string Badge => Group.Safe ? Loc.T("Safe to clean", "Güvenle silinir") : Loc.T("Have a look", "Bir bak");
    // Tinted from the theme's own status colours, so high contrast and light mode follow.
    public Brush BadgeBrush => Application.Current.TryFindResource(Group.Safe ? "Success" : "Caution") is SolidColorBrush b
        ? new SolidColorBrush(b.Color) { Opacity = 0.25 } : Brushes.Transparent;
    public string SizeText => Loc.T($"{Format.Bytes(Group.Bytes)} · {Files.Count} files", $"{Format.Bytes(Group.Bytes)} · {Files.Count} dosya");
    public bool? Checked => Files.All(f => f.Selected) ? true : Files.Any(f => f.Selected) ? null : false;
    public bool Open { get; set; }
    public IEnumerable<FileVm> Shown => Open ? Files.Take(Cap) : [];
    public Visibility FilesVisibility => Open ? Visibility.Visible : Visibility.Collapsed;
    public string MoreText => Loc.T($"and {Files.Count - Cap} smaller files (they follow the group's tick)", $"ve {Files.Count - Cap} küçük dosya daha (grubun işaretine uyar)");
    public Visibility MoreVisibility => Open && Files.Count > Cap ? Visibility.Visible : Visibility.Collapsed;
    public string ToggleText => Open ? Loc.T("Hide files", "Dosyaları gizle") : Loc.T("Show files", "Dosyaları göster");
    public string ToggleName => $"{ToggleText}: {Label}";
    public void Refresh() => PropertyChanged?.Invoke(this, new(""));
    public event PropertyChangedEventHandler? PropertyChanged;
    public override string ToString() => $"{Label}, {SizeText}, {Badge}";
}

/// <summary>"See files": what a cleaner would remove, grouped by where it comes from, with advice; untick to keep.</summary>
public partial class FilesWindow : Window
{
    readonly CleanTarget _target;
    List<FileGroupVm> _groups = [];
    List<FileVm> _all = [];

    /// <summary>Files the user chose to keep (full paths).</summary>
    public HashSet<string> Keep { get; }

    public FilesWindow(CleanTarget target, HashSet<string> keep)
    {
        InitializeComponent();
        _target = target;
        Keep = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        Title = target.Name;
        Header.Text = target.Name;
        Sub.Text = Loc.T("Grouped by where the files come from. Ticked groups are cleaned; anything marked \"Have a look\" is kept unless you tick it.",
                         "Dosyalar nereden geldiğine göre gruplandı. İşaretli gruplar temizlenir; \"Bir bak\" yazanlar sen işaretlemedikçe korunur.");
        SearchBox.Attach(Search, Loc.T("Search files", "Dosya ara"));
        SafeButton.Content = Loc.T("Only the safe ones", "Yalnız güvenli olanlar");
        NoneButton.Content = Loc.T("Select none", "Hiçbirini seçme");
        FolderButton.Content = Loc.T("Open folder", "Klasörü aç");
        DoneButton.Content = Loc.T("Done", "Tamam");
        System.Windows.Automation.AutomationProperties.SetName(Groups, target.Name);
        Loaded += async (_, _) =>
        {
            var groups = await Task.Run(() => FileGroups.List(_target));
            _groups = groups.Select(g => new FileGroupVm(g, g.Files.Select(f => new FileVm(f, !Keep.Contains(f.FullName))).ToList())).ToList();
            _all = _groups.SelectMany(g => g.Files).ToList();
            Loading.Visibility = Visibility.Collapsed;
            Empty.Text = Loc.T("Nothing to clean here.", "Burada temizlenecek bir şey yok.");
            Empty.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Groups.ItemsSource = _groups;
            UpdateTotal();
        };
    }

    void OnSearch(object sender, TextChangedEventArgs e)
    {
        var q = Search.Text.Trim();
        bool flat = q.Length > 0;
        Flat.Visibility = flat ? Visibility.Visible : Visibility.Collapsed;
        Groups.Visibility = flat ? Visibility.Collapsed : Visibility.Visible;
        Flat.ItemsSource = flat ? _all.Where(f => f.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                               || f.Folder.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList() : null;
        if (!flat) foreach (var g in _groups) g.Refresh();
    }

    void UpdateTotal()
    {
        long sel = _all.Where(f => f.Selected).Sum(f => f.File.Length);
        long kept = _all.Where(f => !f.Selected).Sum(f => f.File.Length);
        Total.Text = Loc.T($"{Format.Bytes(sel)} will be cleaned", $"{Format.Bytes(sel)} temizlenecek")
            + (kept > 0 ? Loc.T($" · {Format.Bytes(kept)} kept", $" · {Format.Bytes(kept)} korunacak") : "");
    }

    void OnTick(object sender, RoutedEventArgs e)
    {
        foreach (var g in _groups) g.Refresh();
        UpdateTotal();
    }

    void OnGroupTick(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { DataContext: FileGroupVm g }) return;
        bool on = g.Checked != true; // mixed or off → all on; all on → all off
        foreach (var f in g.Files) f.Selected = on;
        g.Refresh(); UpdateTotal();
    }

    void OnExpand(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: FileGroupVm g }) return;
        g.Open = !g.Open; g.Refresh();
    }

    void OnSafe(object sender, RoutedEventArgs e)
    {
        foreach (var g in _groups) foreach (var f in g.Files) f.Selected = g.Group.Safe;
        foreach (var g in _groups) g.Refresh();
        UpdateTotal();
    }

    void OnNone(object sender, RoutedEventArgs e)
    {
        foreach (var f in _all) f.Selected = false;
        foreach (var g in _groups) g.Refresh();
        UpdateTotal();
    }

    void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && Flat.SelectedItem is FileVm f) { f.Selected = !f.Selected; OnTick(sender, e); e.Handled = true; }
    }

    void OnFolder(object sender, RoutedEventArgs e)
    {
        if (Flat.IsVisible && Flat.SelectedItem is FileVm f) Process.Start("explorer.exe", $"/select,\"{f.File.FullName}\"");
        else if (Groups.SelectedItem is FileGroupVm g && Directory.Exists(g.Folder)) Process.Start("explorer.exe", $"\"{g.Folder}\"");
        else if (_target.Roots().FirstOrDefault() is { } root) Process.Start("explorer.exe", $"\"{root}\"");
    }

    void OnDone(object sender, RoutedEventArgs e)
    {
        foreach (var f in _all)
            if (f.Selected) Keep.Remove(f.File.FullName); else Keep.Add(f.File.FullName);
        DialogResult = true;
    }
}
