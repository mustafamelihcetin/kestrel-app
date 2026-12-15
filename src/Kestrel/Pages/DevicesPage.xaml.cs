using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.Checks;
using Kestrel.Core.History;

namespace Kestrel.Pages;

/// <summary>One device row: what it did this week in words, and what to do when it keeps dropping off.</summary>
public sealed class DeviceVm(DeviceSummary d, bool usbPowerOn)
{
    public DeviceSummary Device => d;
    public string Name => d.Name;

    bool Wireless => d.Category == "AudioEndpoint" || d.Name.Contains("Receiver", StringComparison.OrdinalIgnoreCase) || d.Name.Contains("Alıcı", StringComparison.OrdinalIgnoreCase)
                     || d.Name.Contains("Bluetooth", StringComparison.OrdinalIgnoreCase);
    bool Usb => d.Key.StartsWith("USB:", StringComparison.Ordinal) || d.Category is "USB" or "HIDClass" or "Mouse" or "Keyboard" or "Biometric";

    public string Glyph => d.Category switch
    {
        "AudioEndpoint" or "MEDIA" => "", "Mouse" => "", "Keyboard" => "", "Monitor" => "", "Net" => "",
        "Biometric" => "", "Bluetooth" => "", "PrintQueue" or "Printer" => "", "DiskDrive" or "WPD" => "", _ => "",
    };

    string ToneKey => d.Failures > 0 ? "Critical" : d.Flapping ? "Caution" : "Success";
    public Brush? Tone => Application.Current.TryFindResource(d.Virtual ? "TextFillColorSecondaryBrush" : ToneKey) as Brush;
    public Brush Soft => new SolidColorBrush(Tone is SolidColorBrush s ? Color.FromArgb(0x26, s.Color.R, s.Color.G, s.Color.B) : Colors.Transparent);

    public string Detail
    {
        get
        {
            var parts = new List<string>();
            if (d.Removals > 0) parts.Add(Loc.T($"dropped off {d.Removals}×", $"{d.Removals} kez koptu"));
            if (d.Connects > 0) parts.Add(Loc.T($"connected {d.Connects}×", $"{d.Connects} kez bağlandı"));
            parts.Add(Loc.T($"last {When(d.Last)}", $"son: {When(d.Last)}"));
            return string.Join(" · ", parts);
        }
    }

    static string When(DateTime t) =>
        t.Date == DateTime.Today ? Loc.T($"today {t:HH:mm}", $"bugün {t:HH:mm}")
        : t.Date == DateTime.Today.AddDays(-1) ? Loc.T($"yesterday {t:HH:mm}", $"dün {t:HH:mm}")
        : t.ToString("d MMM HH:mm", Loc.Culture);

    /// <summary>Plain advice, most likely cause first (cable or port, then power saving, then range or battery).</summary>
    public string Advice =>
        d.Failures > 0 ? Loc.T("Windows took it off because it reported a fault. Try another port or cable; if it keeps happening, the device itself may be failing.",
                               "Windows, aygıt arıza bildirdiği için onu çıkardı. Başka bir giriş ya da kablo dene; sürerse aygıtın kendisi arızalı olabilir.")
        : !d.Flapping || d.Virtual ? ""
        : Wireless && !Usb ? Loc.T("Keeps dropping off: usually range, a low battery or a crowded 2.4 GHz band. Keep it closer, charge it, or move the receiver to a front port or an extension cable.",
                                   "Sık kopuyor: genelde menzil, zayıf pil ya da kalabalık 2,4 GHz bandı. Yaklaştır, şarj et ya da alıcıyı öndeki bir girişe veya uzatma kablosuna tak.")
        : Loc.T("Keeps dropping off on its own: usually the cable, the port or USB power saving. Plug it straight into the PC (not a hub), ideally a back port." + (usbPowerOn ? " If that doesn't help, turn off USB power saving." : ""),
                "Kendi kendine kopuyor: genelde kablo, giriş ya da USB güç tasarrufu. Hub yerine doğrudan bilgisayara, tercihen arkadaki bir girişe tak." + (usbPowerOn ? " Geçmezse USB güç tasarrufunu kapat." : ""));
    public Visibility AdviceVisibility => Advice.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>The one fix Kestrel can make itself, offered only where it applies and only while it is on.</summary>
    public bool OffersUsbPower => usbPowerOn && d.Flapping && !d.Virtual && (Usb || Wireless);
    public string ActionText => Loc.T("Turn off USB power saving", "USB güç tasarrufunu kapat");
    public Visibility ActionVisibility => OffersUsbPower ? Visibility.Visible : Visibility.Collapsed;
}

/// <summary>Performance › Devices: what was plugged in and out, which device keeps dropping off (the chime), and why.</summary>
public partial class DevicesPage : UserControl, IPage, IRefreshable
{
    bool _loaded, _busy, _showVirtual;
    List<DeviceSummary> _all = [];
    readonly System.Windows.Threading.DispatcherTimer _live = new() { Interval = TimeSpan.FromSeconds(20) };

    public DevicesPage()
    {
        InitializeComponent();
        Header.Text = Loc.T("Devices", "Cihazlar");
        RescanButton.Content = Loc.T("Check again", "Yeniden denetle");
        AttentionHeader.Text = Loc.T("Worth a look", "Bakmaya değer");
        AllHeader.Text = Loc.T("Last 7 days", "Son 7 gün");
        Note.Text = Loc.T("From Windows' own Plug and Play records. Devices started during a boot or after sleep aren't counted as plugged in.",
                          "Windows'un kendi Tak ve Çalıştır kayıtlarından. Açılışta ya da uykudan dönüşte başlatılan aygıtlar takılmış sayılmaz.");
        System.Windows.Automation.AutomationProperties.SetName(AllList, AllHeader.Text);
        System.Windows.Automation.AutomationProperties.SetName(AttentionList, AttentionHeader.Text);
        // While the page is open, a device that comes or goes shows up without pressing anything.
        _live.Tick += (_, _) => { if (IsVisible) _ = Load(quiet: true); };
        IsVisibleChanged += (_, _) => { if (IsVisible) _live.Start(); else _live.Stop(); };
    }

    public void OnShown() { if (!_loaded) { _loaded = true; _ = Load(); } }
    public void SetLayout(WidthClass w) { }
    public void Reload() => _ = Load();

    async Task Load(bool quiet = false)
    {
        if (_busy) return;
        _busy = true; RescanButton.IsEnabled = false;
        if (!quiet) Loading.Visibility = Visibility.Visible;
        var (list, usbOn) = await Task.Run(() => (Devices.Read(), UsbPower.IsOn));
        _all = list;
        Show(usbOn);
        Loading.Visibility = Visibility.Collapsed;
        _busy = false; RescanButton.IsEnabled = true;
    }

    void Show(bool usbOn)
    {
        var real = _all.Where(d => !d.Virtual).ToList();
        var attention = real.Where(d => d.Flapping || d.Failures > 0).ToList();
        AttentionList.ItemsSource = attention.Select(d => new DeviceVm(d, usbOn)).ToList();
        AttentionHeader.Visibility = AttentionCard.Visibility = attention.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var rest = (_showVirtual ? _all : real).Except(attention).ToList();
        AllList.ItemsSource = rest.Select(d => new DeviceVm(d, usbOn)).ToList();
        int virt = _all.Count(d => d.Virtual);
        VirtualToggle.Content = _showVirtual ? Loc.T("Hide virtual devices", "Sanal aygıtları gizle")
                                             : Loc.T($"Show virtual devices ({virt}): VPN, printers, network ports", $"Sanal aygıtları göster ({virt}): VPN, yazıcılar, ağ bağlantı noktaları");
        VirtualToggle.Visibility = virt > 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Text = attention.Count switch
        {
            0 when real.Count == 0 => Loc.T("Nothing was plugged in or out in the last 7 days.", "Son 7 günde takılıp çıkarılan bir şey yok."),
            0 => Loc.T("No device keeps dropping off. What came and went this week is below.", "Kendi kendine kopan bir aygıt yok. Bu hafta takılıp çıkarılanlar aşağıda."),
            1 => Loc.T($"{attention[0].Name} keeps dropping off; that is likely the connect/disconnect sound you hear.",
                       $"{attention[0].Name} sık kopuyor; duyduğun bağlandı/koptu sesi büyük olasılıkla bundan."),
            _ => Loc.T($"{attention.Count} devices keep dropping off; the most frequent is {attention[0].Name}.",
                       $"{attention.Count} aygıt sık kopuyor; en sık kopan {attention[0].Name}."),
        };
    }

    void OnRescan(object sender, RoutedEventArgs e) => _ = Load();

    void OnVirtual(object sender, RoutedEventArgs e) { _showVirtual = !_showVirtual; Show(UsbPower.IsOn); }

    void OnAction(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DeviceVm v } || !v.OffersUsbPower) return;
        try
        {
            UsbPower.TurnOff(Journal.Shared);
            Banner.Show(BannerKind.Success, Loc.T("USB power saving is off. Watch whether the sound stops; you can turn it back on from History.",
                                                  "USB güç tasarrufu kapatıldı. Sesin kesilip kesilmediğine bak; Geçmiş'ten geri açabilirsin."));
            Show(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { Banner.Show(BannerKind.Critical, ex.Message); }
    }
}
