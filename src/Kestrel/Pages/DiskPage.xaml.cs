using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Kestrel.Core;
using Kestrel.Core.Cleanup;

namespace Kestrel.Pages;

public sealed class DiskVm(DiskItem item, double share)
{
    public DiskItem Item { get; set; } = item;
    public string Name => Item.Name;
    public string Glyph => Item.IsFolder ? "\uE8B7" : "\uE8A5";
    public string Sub => !Item.IsFolder ? Loc.T("File", "Dosya") : Item.Bytes < 0 ? Loc.T("Measuring…", "Ölçülüyor…")
        : Loc.T($"{Item.Files:N0} files · {Share:P0}", $"{Item.Files:N0} dosya · %{Share * 100:0}");
    public double Share { get; set; } = share;
    public double BarWidth { get; set; }
    public string SizeText => Item.Bytes < 0 ? "…" : Format.Bytes(Item.Bytes);
    public override string ToString() => $"{Name}, {SizeText}";
}

public partial class DiskPage : UserControl, IPage
{
    string _current = "";
    CancellationTokenSource? _cts;
    List<DiskVm> _rows = [];
    readonly Dictionary<string, List<DiskItem>> _cache = new(StringComparer.OrdinalIgnoreCase);

    public DiskPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Disk map", "Disk haritası");
        Summary.Text = Loc.T("What takes up space. Double-click a folder to look inside.", "Yeri ne kaplıyor. İçine bakmak için klasöre çift tıkla.");
        PickButton.Content = Loc.T("Choose folder…", "Klasör seç…");
        ExplorerButton.Content = Loc.T("Open in Explorer", "Explorer'da aç");
        System.Windows.Automation.AutomationProperties.SetName(UpButton, Loc.T("Up one level", "Bir üst klasör"));
        System.Windows.Automation.AutomationProperties.SetName(Drives, Loc.T("Drive", "Sürücü"));
        System.Windows.Automation.AutomationProperties.SetName(List, Loc.T("Folders by size", "Boyuta göre klasörler"));
        Drives.ItemsSource = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).Select(d => d.Name).ToList();
        List.SizeChanged += (_, _) => Resize();
    }

    public void OnShown() { if (_current == "" && Drives.Items.Count > 0) Drives.SelectedIndex = 0; }
    public void SetLayout(WidthClass w) { }

    void OnDrive(object sender, SelectionChangedEventArgs e) { if (Drives.SelectedItem is string d) _ = Show(d); }

    async Task Show(string folder)
    {
        _cts?.Cancel();
        var cts = _cts = new CancellationTokenSource();
        _current = folder;
        PathText.Text = folder;
        UpButton.IsEnabled = Directory.GetParent(folder) is not null;
        Loading.Visibility = Visibility.Visible;
        LoadingText.Text = "";
        List.ItemsSource = null;
        try
        {
            if (_cache.TryGetValue(folder, out var cached)) { Present(folder, cached, final: true); return; }
            var listing = await Task.Run(() => DiskMap.Listing(folder), cts.Token);
            if (cts.IsCancellationRequested) return;
            var current = listing.ToDictionary(i => i.Path, StringComparer.OrdinalIgnoreCase);
            Present(folder, listing, final: false);
            var pending = 0;
            await Task.Run(() => DiskMap.Measure(listing.Where(i => i.IsFolder).ToList(), done =>
            {
                lock (current) current[done.Path] = done;
                if (Interlocked.Increment(ref pending) % 4 == 0)
                    Dispatcher.BeginInvoke(() => { if (_cts == cts) { lock (current) Present(folder, current.Values.ToList(), false); } });
            }, cts.Token), cts.Token);
            var result = current.Values.ToList();
            _cache[folder] = result;
            if (_cts == cts) Present(folder, result, final: true);
        }
        catch (OperationCanceledException) { }
    }

    void Present(string folder, List<DiskItem> items, bool final)
    {
        Loading.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LoadingText.Text = items.Count == 0 ? Loc.T("Empty or not accessible.", "Boş ya da erişilemiyor.") : "";
        var keep = (List.SelectedItem as DiskVm)?.Item.Path;
        long total = Math.Max(1, items.Where(i => i.Bytes > 0).Sum(i => i.Bytes));
        _rows = items.OrderByDescending(i => i.Bytes).Take(300).Select(i => new DiskVm(i, Math.Max(0, (double)i.Bytes / total))).ToList();
        List.ItemsSource = _rows;
        Resize();
        List.SelectedItem = _rows.FirstOrDefault(r => r.Item.Path == keep) ?? (_rows.Count > 0 ? _rows[0] : null);
        int left = items.Count(i => i.Bytes < 0);
        PathText.Text = $"{folder} — {Format.Bytes(items.Where(i => i.Bytes > 0).Sum(i => i.Bytes))}"
            + (final || left == 0 ? "" : Loc.T($" · measuring {left} folders…", $" · {left} klasör ölçülüyor…"));
    }

    void Resize()
    {
        double max = _rows.Count > 0 ? Math.Max(1e-9, _rows.Max(r => r.Share)) : 1;
        double w = Math.Max(40, List.ActualWidth * 0.36);
        foreach (var r in _rows) r.BarWidth = Math.Max(2, r.Share / max * w);
        List.Items.Refresh();
    }

    void OnOpen(object sender, MouseButtonEventArgs e) => OpenSelected();
    void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { OpenSelected(); e.Handled = true; }
        else if (e.Key == Key.Back) { OnUp(sender, e); e.Handled = true; }
    }

    void OpenSelected()
    {
        if (List.SelectedItem is DiskVm { Item.IsFolder: true } v) _ = Show(v.Item.Path);
    }

    void OnUp(object sender, RoutedEventArgs e)
    {
        if (Directory.GetParent(_current) is { } p) _ = Show(p.FullName);
    }

    void OnPick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = _current };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) _ = Show(dlg.FolderName);
    }

    void OnExplorer(object sender, RoutedEventArgs e)
    {
        var target = (List.SelectedItem as DiskVm)?.Item.Path ?? _current;
        if (target.Length > 0) Process.Start("explorer.exe", $"/select,\"{target}\"");
    }
}
