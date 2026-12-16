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
using Kestrel.Core.Startup;

namespace Kestrel.Pages;

public sealed class EntryVm(AutostartEntry e) : INotifyPropertyChanged
{
    public AutostartEntry Entry { get; } = e;
    public string Name => Entry.Name;
    public string Subline => string.Join("  ·  ", new[] { Entry.Publisher, Labels.Source(Entry.Source), TriggerText, RunningText }.Where(s => !string.IsNullOrEmpty(s)));
    string TriggerText => Entry.Data.GetValueOrDefault("trigger") switch
    {
        "logon" => Loc.T("runs when you sign in", "oturum açınca çalışır"),
        "boot" => Loc.T("runs when Windows starts", "Windows açılınca çalışır"),
        _ => "",
    };
    string RunningText => Entry.Data.GetValueOrDefault("running") switch
    {
        "True" => Loc.T("running now", "şu an çalışıyor"),
        "False" => Loc.T("not running", "çalışmıyor"),
        _ => "",
    };
    public ImageSource? Icon { get; set; }
    public string Glyph => Labels.SourceGlyph(Entry.Source);
    public Visibility GlyphVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;
    public bool IsOn => Entry.State != EntryState.Disabled;
    public bool CanToggle => Entry.CanToggle;
    public string ToggleName => Loc.T($"{Entry.Name} starts with Windows", $"{Entry.Name} Windows ile başlar");

    public (string text, string glyph, string brush)? Badge => Entry.State switch
    {
        // "Off" is left to the switch next to it: saying it twice is noise.
        EntryState.Delayed => (Loc.T("Delayed", "Ertelendi"), "\uE916", "Info"),
        _ when Entry.Trust == TrustClass.Missing => (Loc.T("File missing", "Dosya yok"), "\uE7BA", "Caution"),
        _ when Entry.Trust == TrustClass.Unsigned && !KnownEntries.IsFamily(Entry) => (Loc.T("Unsigned", "İmzasız"), "\uE946", "TextFillColorSecondaryBrush"),
        _ => null,
    };
    public Visibility BadgeVisibility => Badge is null ? Visibility.Collapsed : Visibility.Visible;
    public string StateText => Badge?.text ?? "";
    public string StateGlyph => Badge?.glyph ?? "";
    public Brush? StateBrush => Badge is { } b ? Application.Current.TryFindResource(b.brush) as Brush : null;

    public void Refresh()
    {
        foreach (var p in new[] { nameof(IsOn), nameof(Badge), nameof(BadgeVisibility), nameof(StateText), nameof(StateGlyph), nameof(StateBrush) })
            Changed(p);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));
    public override string ToString() => $"{Name}, {(IsOn ? Loc.T("on", "açık") : Loc.T("off", "kapalı"))}";
}

public partial class StartupPage : UserControl, IPage, IRefreshable
{
    bool _stale;
    bool _busy;
    List<EntryVm> _all = [];
    bool _loaded, _scanning, _loadedOnce;

    record Fact(string Label, string Value);

    public static StartupPage? Current { get; private set; }

    /// <summary>From the title-bar search: show everything, filtered to this name.</summary>
    public void Find(string name) { ShowFilter.SelectedIndex = 2; SourceFilter.SelectedIndex = 0; Search.Text = name; }

    public void ShowNeedsALook() { ShowFilter.SelectedIndex = 4; SourceFilter.SelectedIndex = 0; }

    public StartupPage()
    {
        InitializeComponent();
        // Undo in History (or a change on another page) must not leave this page showing the old state.
        Journal.Shared.Changed += () => Dispatcher.BeginInvoke(() => { if (!IsVisible) _stale = true; });
        Current = this;
        Header.Text = Loc.T("Startup", "Başlangıç");
        RefreshLabel.Text = Loc.T("Rescan", "Yeniden tara");
        LoadingText.Text = Loc.T("Looking in every place Windows starts things from…", "Windows'un bir şey başlattığı her yere bakılıyor…");
        SearchBox.Attach(Search, Loc.T("Search name, publisher or path", "Ad, yayıncı ya da yol ara"));
        ShowFilter.ItemsSource = new[]
        {
            Loc.T("Programs you installed", "Yüklediğin programlar"),
            Loc.T("Everything but Windows", "Windows dışındakiler"),
            Loc.T("Everything", "Hepsi"),
            Loc.T("Turned off or delayed", "Kapalı ya da ertelenmiş"),
            Loc.T("Needs a look", "Bakılması gerekenler"),
        };
        ShowFilter.SelectedIndex = 0;
        SourceFilter.ItemsSource = new[]
        {
            Loc.T("All sources", "Tüm kaynaklar"),
            Loc.T("Apps", "Uygulamalar"),
            Loc.T("Scheduled tasks", "Zamanlanmış görevler"),
            Loc.T("Services", "Hizmetler"),
            Loc.T("Drivers", "Sürücüler"),
            Loc.T("System hooks", "Sistem kancaları"),
            Loc.T("Office add-ins", "Office eklentileri"),
        };
        SourceFilter.SelectedIndex = 0;
        System.Windows.Automation.AutomationProperties.SetName(ShowFilter, Loc.T("Show", "Göster"));
        System.Windows.Automation.AutomationProperties.SetName(SourceFilter, Loc.T("Source", "Kaynak"));
        System.Windows.Automation.AutomationProperties.SetName(List, Loc.T("Startup entries", "Başlangıç kayıtları"));
        System.Windows.Automation.AutomationProperties.SetName(RefreshButton, RefreshLabel.Text);
        System.Windows.Automation.AutomationProperties.SetName(Facts, Loc.T("Details", "Ayrıntılar"));
        FactsExpander.Header = Loc.T("Technical details", "Teknik ayrıntılar");
        DelayButton.Content = Loc.T($"Delay {StartupActions.DefaultDelaySeconds} s", $"{StartupActions.DefaultDelaySeconds} sn ertele");
        OpenButton.Content = Loc.T("Open file location", "Dosya konumunu aç");
        SearchButton.Content = Loc.T("Search online", "Çevrimiçi ara");
        VirusTotalButton.Content = Loc.T("Check on VirusTotal", "VirusTotal'da kontrol et");
        VirusTotalButton.ToolTip = Loc.T("Opens VirusTotal's report for this file in your browser. Only the file's fingerprint (SHA-256) is used; the file itself is never sent.",
                                         "Bu dosyanın VirusTotal raporunu tarayıcıda açar. Yalnız dosyanın parmak izi (SHA-256) kullanılır; dosyanın kendisi asla gönderilmez.");
        ShowDetail(null);
    }

    public void Reload() => _ = Scan();

    public void OnShown()
    {
        if (!_loaded || _stale) { _loaded = true; _stale = false; _ = Scan(); }
    }

    public void SetLayout(WidthClass w)
    {
        bool side = w == WidthClass.Wide;
        ListCol.Width = new GridLength(side ? 3 : 1, GridUnitType.Star);
        GapCol.Width = new GridLength(side ? 16 : 0);
        DetailCol.Width = side ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
        DetailCol.MinWidth = side ? 300 : 0;
        GapRow.Height = new GridLength(side ? 0 : 16);
        DetailRow.Height = side ? new GridLength(0) : GridLength.Auto;
        DetailCard.MaxHeight = side ? double.PositiveInfinity : 360;
        Grid.SetColumn(DetailCard, side ? 2 : 0);
        Grid.SetRow(DetailCard, side ? 0 : 2);
        Search.Width = w == WidthClass.Narrow ? 200 : 260;
    }

    async Task Scan()
    {
        if (_scanning) return;
        _scanning = true;
        var keep = (List.SelectedItem as EntryVm)?.Entry.Id;
        Loading.Visibility = Visibility.Visible; Empty.Visibility = Visibility.Collapsed;
        RefreshButton.IsEnabled = false;
        var raw = await SystemState.Startup(refresh: _loadedOnce);
        _loadedOnce = true;
        var skipped = SystemState.SkippedLocations.ToList();
        var entries = await Task.Run(() => raw.Select(e => new EntryVm(e) { Icon = FileIcons.For(e.ImagePath) }).ToList());
        _all = entries
            .OrderBy(v => v.Entry.Trust == TrustClass.Windows)
            .ThenBy(v => v.Entry.Source)
            .ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Loading.Visibility = Visibility.Collapsed;
        RefreshButton.IsEnabled = true;
        _scanning = false;
        ApplyFilter();
        if (keep is not null) List.SelectedItem = _all.FirstOrDefault(v => v.Entry.Id == keep);
        if (List.SelectedItem is null && List.Items.Count > 0) List.SelectedIndex = 0;
        if (skipped.Count > 0 && !Elevation.IsAdmin)
            Banner.Show(BannerKind.Info, Loc.T($"Some places need admin rights to read: {string.Join(", ", skipped)}.",
                $"Bazı yerleri okumak için yönetici izni gerekiyor: {string.Join(", ", skipped)}."),
                Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
        UpdateSummary();
    }

    void UpdateSummary()
    {
        int on = SystemState.AppsOn(_all.Select(v => v.Entry));
        // Same scope as "on" (programs, not Windows' own services and tasks), so the bar compares like with like.
        bool App(AutostartEntry x) => x.Trust is not (TrustClass.Windows or TrustClass.Missing) && (x.Source is SourceKind.RunKey or SourceKind.StartupFolder || x.State == EntryState.Delayed);
        int off = _all.Count(v => App(v.Entry) && v.Entry.State != EntryState.Enabled);
        int risky = _all.Count(v => v.Entry.Trust is TrustClass.Unsigned or TrustClass.Missing && v.Entry.State == EntryState.Enabled);
        int gone = _all.Count(v => SystemState.IsBroken(v.Entry));
        int delayed = _all.Count(v => App(v.Entry) && v.Entry.State == EntryState.Delayed);
        // One sentence that says what it means, then the figures.
        Summary.Text = gone > 0
            ? Loc.T($"{gone} entries belong to programs that are gone — remove them.", $"{gone} başlangıç kaydı artık olmayan programlara ait. Temizleyebilirsin.")
            : on > 8 ? Loc.T($"{on} programs start with Windows. Turning off a few you don't need speeds up sign-in.", $"{on} program Windows'la başlıyor. Gerekmeyen birkaçını kapatmak açılışı hızlandırır.")
            : Loc.T($"Tidy: {on} programs start with Windows.", $"Derli toplu: {on} program Windows'la başlıyor.");
        Summary.FontSize = 16;
        Summary.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        double all = Math.Max(1, on + off);
        Stats.Set([
            new("\uE7E8", on.ToString(), Loc.T("start with your PC", "bilgisayarla başlıyor"), Tone.Accent, on / all),
            new("\uE916", delayed.ToString(), Loc.T("delayed", "ertelenmiş"), Tone.Info, delayed / all),
            new("\uE769", (off - delayed).ToString(), Loc.T("off", "kapalı"), Tone.Neutral, (off - delayed) / all),
            new("\uE7BA", risky.ToString(), Loc.T("unsigned or missing", "tanınmayan ya da silinmiş"), risky > 0 ? Tone.Caution : Tone.Neutral),
        ]);
    }

    void OnFilter(object sender, RoutedEventArgs e) => ApplyFilter();

    void ApplyFilter()
    {
        if (!IsInitialized || ShowFilter is null || SourceFilter is null) return;
        var q = Search.Text.Trim();
        IEnumerable<EntryVm> items = _all;
        items = ShowFilter.SelectedIndex switch
        {
            // Microsoft's own tasks and services (Office, Edge updaters) are noise for most people;
            // Microsoft apps that add themselves to Run (Teams, OneDrive, Edge) still show.
            0 => items.Where(v => v.Entry.Trust != TrustClass.Windows
                                  && !(v.Entry.Trust == TrustClass.Microsoft && v.Entry.Source is SourceKind.ScheduledTask or SourceKind.Service)),
            1 => items.Where(v => v.Entry.Trust != TrustClass.Windows),
            3 => items.Where(v => v.Entry.State != EntryState.Enabled),
            4 => items.Where(v => v.Entry.Trust is TrustClass.Missing or TrustClass.Unsigned || v.Entry.Source is SourceKind.ImageHijack or SourceKind.Wmi or SourceKind.Expert
                                  || v.Entry.Source == SourceKind.Winlogon && v.Entry.Data.GetValueOrDefault("default") == "False"),
            _ => items,
        };
        items = SourceFilter.SelectedIndex switch
        {
            1 => items.Where(v => v.Entry.Source is SourceKind.RunKey or SourceKind.StartupFolder or SourceKind.PolicyRun),
            2 => items.Where(v => v.Entry.Source == SourceKind.ScheduledTask),
            3 => items.Where(v => v.Entry.Source == SourceKind.Service),
            4 => items.Where(v => v.Entry.Source == SourceKind.Driver),
            5 => items.Where(v => v.Entry.Source is SourceKind.Winlogon or SourceKind.ImageHijack or SourceKind.AppInit or SourceKind.Wmi or SourceKind.ActiveSetup or SourceKind.Expert),
            6 => items.Where(v => v.Entry.Source == SourceKind.OfficeAddin),
            _ => items,
        };
        if (q.Length > 0)
            items = items.Where(v => v.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || v.Entry.Publisher.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                || v.Entry.Command.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        var list = items.ToList();
        List.ItemsSource = list;
        bool empty = list.Count == 0 && !_scanning;
        Empty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = q.Length > 0 ? Loc.T($"Nothing matches “{q}”.", $"“{q}” ile eşleşen bir şey yok.")
            : Loc.T("Nothing here — a tidy start.", "Burada bir şey yok — temiz bir başlangıç.");
    }

    void OnSelect(object sender, SelectionChangedEventArgs e) => ShowDetail(List.SelectedItem as EntryVm);

    void ShowDetail(EntryVm? v)
    {
        DetailCard.Visibility = v is null ? Visibility.Hidden : Visibility.Visible;
        if (v is null) return;
        var e = v.Entry;
        DIcon.Source = v.Icon;
        DIcon.Visibility = v.Icon is null ? Visibility.Collapsed : Visibility.Visible;
        DName.Text = e.Name;
        bool family = KnownEntries.IsFamily(e);
        DPublisher.Text = family ? Loc.T("Malthen · Kestrel's family", "Malthen · Kestrel ailesi")
            : string.IsNullOrEmpty(e.Publisher) ? Labels.Trust(e.Trust) : $"{e.Publisher} · {Labels.Trust(e.Trust)}";
        var (title, glyph, brush) = Labels.Advice(e.Advice, e.Trust);
        AdviceTitle.Text = title;
        AdviceGlyph.Text = glyph;
        AdviceGlyph.SetResourceReference(TextBlock.ForegroundProperty, brush);
        DNote.Text = !string.IsNullOrEmpty(e.Note) ? e.Note : e.Description;
        if (e.Trust == TrustClass.Unsigned && !family)
            DNote.Text = (DNote.Text.Length > 0 ? DNote.Text.TrimEnd('.') + ". " : "") + Loc.T("It isn't digitally signed, which is common for small tools — it doesn't mean it's harmful.",
                                                                                   "Dijital imzası yok; küçük araçlarda bu yaygındır — zararlı olduğu anlamına gelmez.");
        DNote.Visibility = string.IsNullOrEmpty(DNote.Text) ? Visibility.Collapsed : Visibility.Visible;

        bool leftover = e.Source == SourceKind.RunKey && e.Trust == TrustClass.Missing;
        ToggleButton.Visibility = e.CanToggle ? Visibility.Visible : Visibility.Collapsed;
        ToggleButton.Content = leftover ? Loc.T("Remove leftover", "Kaydı temizle")
            : e.State == EntryState.Disabled ? Loc.T("Turn on", "Aç")
            : e.State == EntryState.Delayed ? Loc.T("Start normally", "Normal başlat")
            : e.Source == SourceKind.ImageHijack ? Loc.T("Remove hijack", "Yönlendirmeyi kaldır") : Loc.T("Turn off", "Kapat");
        DelayButton.Visibility = e.CanDelay && e.State == EntryState.Enabled && e.Trust != TrustClass.Missing ? Visibility.Visible : Visibility.Collapsed;
        OpenButton.IsEnabled = e.ImagePath is not null && File.Exists(e.ImagePath);

        var facts = new List<Fact>
        {
            new(Loc.T("Where it starts from", "Nereden başlıyor"), $"{Labels.Source(e.Source)} — {e.Location}"),
            new(Loc.T("Command", "Komut"), e.Command),
        };
        if (e.ImagePath is not null) facts.Add(new(Loc.T("Program file", "Program dosyası"), e.ImagePath));
        if (!string.IsNullOrEmpty(e.Description) && e.Description != DNote.Text) facts.Add(new(Loc.T("Description", "Açıklama"), e.Description));
        facts.Add(new(Loc.T("Applies to", "Kimi etkiler"), e.MachineWide ? Loc.T("Every user (needs admin to change)", "Tüm kullanıcılar (değiştirmek için yönetici gerekir)") : Loc.T("Only you", "Yalnız sen")));
        if (!e.CanToggle) facts.Add(new(Loc.T("Why it can't be switched here", "Neden buradan değiştirilemez"),
            Loc.T("Turning this off can stop Windows from starting. Kestrel shows it so you know it is there.",
                  "Bunu kapatmak Windows'un açılmasını engelleyebilir. Kestrel yalnızca orada olduğunu bilmen için gösterir.")));
        Facts.ItemsSource = facts;
    }

    void OnToggle(object sender, RoutedEventArgs e)
    {
        if (sender is not Kestrel.Controls.Switch { Tag: EntryVm v }) return;
        List.SelectedItem = v;
        Apply(v, v.IsOn ? StartupActions.Disable : StartupActions.Enable);
    }

    void OnToggleDetail(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not EntryVm v) return;
        if (v.Entry.Source == SourceKind.RunKey && v.Entry.Trust == TrustClass.Missing)
        {
            Apply(v, StartupActions.RemoveLeftover);
            _all.Remove(v);
            ApplyFilter();
            UpdateSummary();
            return;
        }
        Apply(v, v.Entry.State == EntryState.Enabled ? StartupActions.Disable : StartupActions.Enable);
    }

    void OnDelay(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is EntryVm v) Apply(v, (en, j) => StartupActions.Delay(en, j));
    }

    async void Apply(EntryVm v, Action<AutostartEntry, Journal> action)
    {
        // Windows' own services and any driver: switching one off can break sign-in, sound, network or booting.
        var en = v.Entry;
        if (action == StartupActions.Disable && (en.Source == SourceKind.Driver
                || en.Source == SourceKind.Service && en.Trust is TrustClass.Windows or TrustClass.Microsoft)
            && !Safety.Confirm(this, Loc.T(
                $"Turn off {en.Name}?\n\nThis is part of Windows or a driver. Turning it off can stop a feature, a device or even Windows from starting. Do it only if you know what it does.\n\nIt can be turned back on here or in History (after a restart if Windows doesn't start, use the restore point).",
                $"{en.Name} kapatılsın mı?\n\nBu Windows'un bir parçası ya da bir sürücü. Kapatmak bir özelliği, bir cihazı, hatta Windows'un açılmasını durdurabilir. Ne işe yaradığını biliyorsan yap.\n\nBuradan ya da Geçmiş'ten yeniden açılabilir (Windows açılmazsa geri yükleme noktasını kullan).")))
            return;
        await Safety.Before(Banner, Loc.T("startup", "başlangıç"));
        var before = Journal.Shared.Records.Count;
        try
        {
            action(v.Entry, Journal.Shared);
            v.Refresh();
            ShowDetail(v);
            UpdateSummary();
            var group = Journal.Shared.Records.Skip(before).LastOrDefault()?.Group;
            var msg = Journal.Shared.Records.Skip(before).LastOrDefault()?.Title ?? "";
            Banner.Show(BannerKind.Success, msg, Loc.T("Undo", "Geri al"), () =>
            {
                if (group is null) return;
                try { Undo.Group(group, Journal.Shared); _ = Scan(); }
                catch (Exception ex) { Banner.Show(BannerKind.Critical, ex.Message); }
            });
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException
                                   || ex is System.Runtime.InteropServices.COMException c && (uint)c.HResult == 0x80070005)
        {
            Safety.Refused(Banner, Loc.T($"Changing {v.Name} needs admin rights.", $"{v.Name} kaydını değiştirmek için yönetici izni gerekiyor."), ex, "Startup " + v.Entry.Id);
        }
        catch (Exception ex)
        {
            Banner.Show(BannerKind.Critical, ex.Message);
        }
    }

    void OnRefresh(object sender, RoutedEventArgs e) => _ = Scan();

    void OnOpenLocation(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is EntryVm { Entry.ImagePath: { } p } && File.Exists(p))
            Process.Start("explorer.exe", $"/select,\"{p}\"");
    }

    void OnSearchOnline(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not EntryVm v) return;
        var q = Uri.EscapeDataString($"{(v.Entry.ImagePath is { } p ? Path.GetFileName(p) : v.Name)} startup");
        Process.Start(new ProcessStartInfo($"https://duckduckgo.com/?q={q}") { UseShellExecute = true });
    }

    // About 50 antivirus engines' verdicts, as Autoruns offers, without an account or API key: only the hash leaves the PC.
    async void OnVirusTotal(object sender, RoutedEventArgs e)
    {
        // One action at a time: a second click while this one waits (restore point, uninstaller) would repeat it.
        if (_busy) return;
        _busy = true;
        try { await OnVirusTotalCore(sender, e); }
        finally { _busy = false; }
    }

    async Task OnVirusTotalCore(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not EntryVm { Entry.ImagePath: { } p } || !File.Exists(p))
        {
            Banner.Show(BannerKind.Info, Loc.T("There's no file to check for this entry.", "Bu girişin kontrol edilecek bir dosyası yok."));
            return;
        }
        try
        {
            var hash = await Task.Run(() =>
            {
                using var fs = File.OpenRead(p);
                return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)).ToLowerInvariant();
            });
            Process.Start(new ProcessStartInfo($"https://www.virustotal.com/gui/file/{hash}") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Banner.Show(BannerKind.Caution, Loc.T("Windows didn't let Kestrel read this file.", "Windows bu dosyayı okumaya izin vermedi."));
        }
    }
}
