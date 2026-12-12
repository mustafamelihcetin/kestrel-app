using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

/// <summary>"See files": what a cleaner would remove, largest first; untick to keep.</summary>
public partial class FilesWindow : Window
{
    readonly CleanTarget _target;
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
        Sub.Text = Loc.T("Ticked files will be cleaned. Untick anything you want to keep.", "İşaretli dosyalar temizlenir. Saklamak istediklerinin işaretini kaldır.");
        SearchBox.Attach(Search, Loc.T("Search files", "Dosya ara"));
        AllButton.Content = Loc.T("Select all", "Hepsini seç");
        NoneButton.Content = Loc.T("Select none", "Hiçbirini seçme");
        FolderButton.Content = Loc.T("Open folder", "Klasörü aç");
        DoneButton.Content = Loc.T("Done", "Tamam");
        System.Windows.Automation.AutomationProperties.SetName(List, target.Name);
        Loaded += async (_, _) =>
        {
            var files = await Task.Run(() => CleanupScanner.ListFiles(_target));
            _all = files.Select(f => new FileVm(f, !Keep.Contains(f.FullName))).ToList();
            Loading.Visibility = Visibility.Collapsed;
            Empty.Text = Loc.T("Nothing to clean here.", "Burada temizlenecek bir şey yok.");
            Empty.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            Apply();
        };
    }

    void Apply()
    {
        var q = Search.Text.Trim();
        List.ItemsSource = q.Length == 0 ? _all : _all.Where(f => f.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                                                   || f.Folder.Contains(q, StringComparison.CurrentCultureIgnoreCase)).ToList();
        UpdateTotal();
    }

    void UpdateTotal()
    {
        long sel = _all.Where(f => f.Selected).Sum(f => f.File.Length);
        int kept = _all.Count(f => !f.Selected);
        Total.Text = Loc.T($"{Format.Bytes(sel)} will be cleaned", $"{Format.Bytes(sel)} temizlenecek")
            + (kept > 0 ? Loc.T($" · {kept} kept", $" · {kept} dosya korunacak") : "")
            + (_all.Count >= 5000 ? Loc.T(" · showing the 5,000 largest", " · en büyük 5.000 dosya gösteriliyor") : "");
    }

    void OnSearch(object sender, TextChangedEventArgs e) => Apply();
    void OnTick(object sender, RoutedEventArgs e) => UpdateTotal();

    void SetVisible(bool on)
    {
        foreach (var f in (IEnumerable<FileVm>)List.ItemsSource) f.Selected = on;
        UpdateTotal();
    }

    void OnAll(object sender, RoutedEventArgs e) => SetVisible(true);
    void OnNone(object sender, RoutedEventArgs e) => SetVisible(false);

    void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && List.SelectedItem is FileVm f) { f.Selected = !f.Selected; UpdateTotal(); e.Handled = true; }
    }

    void OnFolder(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is FileVm f) Process.Start("explorer.exe", $"/select,\"{f.File.FullName}\"");
        else if (_target.Roots().FirstOrDefault() is { } root) Process.Start("explorer.exe", $"\"{root}\"");
    }

    void OnDone(object sender, RoutedEventArgs e)
    {
        foreach (var f in _all)
            if (f.Selected) Keep.Remove(f.File.FullName); else Keep.Add(f.File.FullName);
        DialogResult = true;
    }
}
