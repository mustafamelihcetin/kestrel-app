using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.Memory;

namespace Kestrel;

/// <summary>A small card on the desktop: memory now, last boot, free space. Its own light process (--card),
/// so it doesn't keep the main window's memory around. Clicking it opens Kestrel.</summary>
public sealed class DesktopCard : Window
{
    readonly Metric _memRow = new("\uE964", Loc.T("Memory", "Bellek"), bar: true),
                    _diskRow = new("\uEDA2", "C:", bar: true),
                    _bootRow = new("\uE7E8", Loc.T("Last boot", "Son açılış"), bar: false),
                    _cpuRow = new("\uE9D9", Loc.T("Processor", "İşlemci"), bar: true),
                    _upRow = new("\uE916", Loc.T("On for", "Açık kalma süresi"), bar: false),
                    _gpuRow = new("\uE7F4", Loc.T("Graphics card", "Ekran kartı"), bar: true);
    readonly WrapPanel _rows = new();

    /// <summary>What the card shows, in this order; the user picks from the gear menu or a right-click.</summary>
    static readonly (string Id, string En, string Tr)[] Choices =
    [
        ("memory", "Memory", "Bellek"), ("cpu", "Processor", "İşlemci"), ("gpu", "Graphics card", "Ekran kartı"), ("disk", "Free space", "Boş alan"),
        ("uptime", "Time since restart", "Açık kalma süresi"), ("boot", "Last boot time", "Son açılış süresi"),
    ];

    static string PrefsFile => AppData.File("card-items.txt");

    static HashSet<string> Shown
    {
        get
        {
            try { var s = File.ReadAllText(PrefsFile).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(); if (s.Count > 0) return s; }
            catch (IOException) { }
            return ["memory", "disk", "uptime"]; // what most people want at a glance; boot time is opt-in
        }
        set { try { File.WriteAllText(PrefsFile, string.Join(",", value)); } catch (IOException) { } }
    }

    static string LookFile => AppData.File("card-look.txt");

    /// <summary>How solid the card's background is: 1 opaque, lower lets the wallpaper show through. Text stays fully opaque.</summary>
    static double Look
    {
        get { try { return double.TryParse(File.ReadAllText(LookFile), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0.3, 1) : 1; } catch (IOException) { return 1; } }
        set { try { File.WriteAllText(LookFile, value.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch (IOException) { } }
    }

    Border? _surface;

    void ApplyLook()
    {
        if (_surface is null) return;
        var c = (Application.Current.TryFindResource("SolidBackgroundFillColorBase") as Color?)
                ?? ((Application.Current.TryFindResource("SolidBackgroundFillColorBaseBrush") as SolidColorBrush)?.Color ?? Colors.Black);
        _surface.Background = new SolidColorBrush(Color.FromArgb((byte)(Look * 255), c.R, c.G, c.B));
        _surface.Effect = Look >= 0.99 ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.2 } : null; // a shadow under glass looks dirty
    }

    /// <summary>Dropped within 24 px of a screen edge, the card snaps flush against it, top and corners included.</summary>
    void Snap()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var mon = MonitorFromWindow(hwnd, 2);
        var info = new MonitorInfo { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(mon, ref info)) return;
        var toDip = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var tl = toDip.Transform(new Point(info.Work.Left, info.Work.Top));
        var br = toDip.Transform(new Point(info.Work.Right, info.Work.Bottom));
        const double near = 24, gap = -8; // the window's 8 px shadow margin goes past the edge: the card itself sits flush
        double l = Left, t = Top;
        if (Math.Abs(l - tl.X) < near) l = tl.X + gap;
        if (Math.Abs(l + ActualWidth - br.X) < near) l = br.X - ActualWidth - gap;
        if (Math.Abs(t - tl.Y) < near) t = tl.Y + gap;
        if (Math.Abs(t + ActualHeight - br.Y) < near) t = br.Y - ActualHeight - gap;
        Left = l; Top = t;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Rect32 { public int Left, Top, Right, Bottom; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct MonitorInfo { public int cbSize; public Rect32 Monitor, Work; public uint Flags; }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    static readonly IntPtr HwndBottom = new(1);
    const uint NoMoveSizeActivate = 0x0001 | 0x0002 | 0x0010; // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct WindowPos { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    /// <summary>WM_WINDOWPOSCHANGING: whatever would raise the card (a click, a drag, Windows) puts it at the bottom instead.</summary>
    IntPtr StayBehind(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != 0x0046 || Topmost) return IntPtr.Zero;
        var p = System.Runtime.InteropServices.Marshal.PtrToStructure<WindowPos>(lParam);
        if ((p.flags & 0x0004) != 0) return IntPtr.Zero; // SWP_NOZORDER: not a z-order change
        p.hwndInsertAfter = HwndBottom;
        System.Runtime.InteropServices.Marshal.StructureToPtr(p, lParam, false);
        return IntPtr.Zero;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MonitorInfo info);

    Metric Row(string id) => id switch { "memory" => _memRow, "cpu" => _cpuRow, "gpu" => _gpuRow, "disk" => _diskRow, "uptime" => _upRow, _ => _bootRow };

    bool _gpuBusy;

    /// <summary>The GPU counters take a moment to query, so they're read off the window's thread.</summary>
    async void RefreshGpu()
    {
        if (_gpuBusy || _gpuRow.Root.Parent is null) return;
        _gpuBusy = true;
        try
        {
            Core.Checks.Gpu.Reading? g;
            // A figure on the desktop is never worth an error box: anything that goes wrong reads as "no data".
            try { g = await Task.Run(Core.Checks.Gpu.Read); }
            catch (Exception ex) { ErrorLog.Write(ex, "Card GPU"); g = null; }
            if (g is null) { _gpuRow.Value.Text = "—"; _gpuRow.Note.Text = Loc.T("no data", "veri yok"); return; }
            _gpuRow.Value.Text = Loc.IsTurkish ? $"%{g.Busy * 100:0}" : $"{g.Busy * 100:0}%";
            _gpuRow.Bar!.Value = g.Busy;
            var mem = g.MemoryTotal > 0 ? $"{Format.Bytes(g.MemoryUsed)} / {Format.Bytes(g.MemoryTotal)}" : Format.Bytes(g.MemoryUsed);
            // Temperature only when the driver reports it (the source Task Manager uses); never a guessed figure.
            _gpuRow.Note.Text = g.Celsius is { } c ? $"{c:0}°C · {mem}" : mem;
            bool hot = g.Celsius > 85, warm = g.Celsius > 75;
            _gpuRow.Tone(hot || g.Busy > 0.85 ? "Critical" : warm || g.Busy > 0.5 ? "Caution" : "Success");
        }
        finally { _gpuBusy = false; }
    }

    void Arrange()
    {
        var shown = Shown;
        _rows.Children.Clear();
        foreach (var c in Choices.Where(c => shown.Contains(c.Id))) _rows.Children.Add(Row(c.Id).Root);
        ApplyLayout();
        Refresh();
    }

    static bool Flag(string name) => File.Exists(AppData.File($"card-{name}.flag"));
    static void Flag(string name, bool on) { try { var f = AppData.File($"card-{name}.flag"); if (on) File.WriteAllText(f, "1"); else File.Delete(f); } catch (IOException) { } }

    /// <summary>Upright column or one wide strip. Either way the figures wrap to a second column or line rather than run
    /// off a small screen, and the card stays inside the screen it is on.</summary>
    void ApplyLayout()
    {
        bool wide = Flag("horizontal");
        var wa = WorkArea();
        _rows.Orientation = wide ? Orientation.Horizontal : Orientation.Vertical;
        _rows.MaxWidth = wide ? Math.Max(240, wa.Width - 40) : double.PositiveInfinity;
        _rows.MaxHeight = wide ? double.PositiveInfinity : Math.Max(200, wa.Height - 40);
        var rows = _rows.Children.OfType<FrameworkElement>().ToList();
        foreach (var r in rows)
        {
            r.Width = wide ? 196 : 224;
            // Space only between figures, so the card's edges are even on both sides.
            r.Margin = wide ? new(0, 8, r == rows[^1] ? 0 : 22, 2) : new(0, 10, 0, 0);
        }
        Topmost = Flag("topmost");
        KeepOnScreen();
    }

    /// <summary>The work area (screen minus taskbar) of the monitor the card is on, in WPF units.</summary>
    Rect WorkArea()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return SystemParameters.WorkArea;
        var info = new MonitorInfo { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, 2), ref info)) return SystemParameters.WorkArea;
        var toDip = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        return new Rect(toDip.Transform(new Point(info.Work.Left, info.Work.Top)), toDip.Transform(new Point(info.Work.Right, info.Work.Bottom)));
    }

    void KeepOnScreen()
    {
        if (!IsLoaded) return;
        var wa = WorkArea();
        Left = Math.Clamp(Left, wa.Left - 8, Math.Max(wa.Left - 8, wa.Right - ActualWidth + 8));
        Top = Math.Clamp(Top, wa.Top - 8, Math.Max(wa.Top - 8, wa.Bottom - ActualHeight + 8));
    }

    ContextMenu Menu()
    {
        // Its own text font: a menu opened from the gear button would otherwise inherit the icon font and draw boxes.
        var m = new ContextMenu { FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13 };
        m.Items.Add(new MenuItem { Header = Loc.T("Show on the card", "Kartta göster"), IsEnabled = false });
        var shown = Shown;
        foreach (var c in Choices)
        {
            var item = new MenuItem { Header = Loc.T(c.En, c.Tr), IsCheckable = true, IsChecked = shown.Contains(c.Id), StaysOpenOnClick = true };
            item.Click += (_, _) =>
            {
                var s = Shown;
                if (item.IsChecked) s.Add(c.Id); else if (s.Count > 1) s.Remove(c.Id); else item.IsChecked = true; // never an empty card
                Shown = s; Arrange();
            };
            m.Items.Add(item);
        }
        m.Items.Add(new Separator());
        m.Items.Add(new MenuItem { Header = Loc.T("Layout", "Düzen"), IsEnabled = false });
        foreach (var (wide, en, tr) in new[] { (false, "Upright", "Dikey"), (true, "Wide strip", "Yatay") })
        {
            var item = new MenuItem { Header = Loc.T(en, tr), IsCheckable = true, IsChecked = Flag("horizontal") == wide };
            item.Click += (_, _) => { Flag("horizontal", wide); ApplyLayout(); };
            m.Items.Add(item);
        }
        var top = new MenuItem { Header = Loc.T("Always on top", "Hep üstte"), IsCheckable = true, IsChecked = Flag("topmost") };
        top.Click += (_, _) =>
        {
            Flag("topmost", top.IsChecked); Topmost = top.IsChecked;
            if (!Topmost) SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, HwndBottom, 0, 0, 0, 0, NoMoveSizeActivate);
        };
        m.Items.Add(top);
        var pin = new MenuItem { Header = Loc.T("Lock in place", "Yerini kilitle"), IsCheckable = true, IsChecked = Flag("locked") };
        pin.Click += (_, _) => Flag("locked", pin.IsChecked);
        m.Items.Add(pin);
        m.Items.Add(new Separator());
        m.Items.Add(new MenuItem { Header = Loc.T("Look", "Görünüm"), IsEnabled = false });
        foreach (var (op, en, tr) in new[] { (1.0, "Solid", "Opak"), (0.7, "Slightly see-through", "Hafif saydam"), (0.4, "See-through", "Saydam") })
        {
            var item = new MenuItem { Header = Loc.T(en, tr), IsCheckable = true, IsChecked = Math.Abs(Look - op) < 0.01, StaysOpenOnClick = false };
            item.Click += (_, _) => { Look = op; ApplyLook(); };
            m.Items.Add(item);
        }
        m.Items.Add(new Separator());
        var open = new MenuItem { Header = Loc.T("Open Kestrel", "Kestrel'i aç") }; open.Click += (_, _) => OpenKestrel(); m.Items.Add(open);
        var hide = new MenuItem { Header = Loc.T("Hide until next sign-in", "Sonraki oturuma kadar gizle") }; hide.Click += (_, _) => Close(); m.Items.Add(hide);
        return m;
    }
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };

    static Mutex? _single;

    public static void Run(Application app)
    {
        _single = new Mutex(true, "Kestrel.Card." + Environment.UserName, out bool first);
        if (!first) { app.Shutdown(); return; }
        var close = new EventWaitHandle(false, EventResetMode.AutoReset, DesktopCardSetting.CloseEventName);
        var card = new DesktopCard();
        new Thread(() => { close.WaitOne(); app.Dispatcher.BeginInvoke(app.Shutdown); }) { IsBackground = true }.Start();
        app.MainWindow = card;
        card.Show();
    }

    /// <summary>One row: icon chip, a short label over a big value, a plain-words note on the right, an optional bar.
    /// The same shape three times, so the eye reads it like a gauge cluster rather than sentences.</summary>
    sealed class Metric
    {
        public readonly Grid Root = new() { Margin = new(0, 10, 0, 0) };
        public readonly TextBlock Value = new() { FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI") };
        public readonly TextBlock Note = new() { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(8, 0, 0, 2), TextAlignment = TextAlignment.Right };
        public readonly Border Chip = new() { Width = 30, Height = 30, CornerRadius = new(8), Margin = new(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Top };
        readonly TextBlock _icon = new() { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        public readonly ProgressBar? Bar;
        public readonly TextBlock Label;

        public Metric(string glyph, string label, bool bar)
        {
            _icon.Text = glyph; Chip.Child = _icon;
            System.Windows.Documents.Typography.SetNumeralAlignment(Value, FontNumeralAlignment.Tabular); // figures don't jump as they change
            Label = new TextBlock { Text = label, FontSize = 11.5 };
            Label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            Value.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            Note.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            Root.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            Root.ColumnDefinitions.Add(new());
            var line = new DockPanel();
            DockPanel.SetDock(Note, Dock.Right);
            line.Children.Add(Note); line.Children.Add(Value);
            var col = new StackPanel { Children = { Label, line } };
            if (bar) { Bar = new ProgressBar { Maximum = 1, Height = 3, MinHeight = 3, Margin = new(0, 5, 0, 0), Focusable = false }; col.Children.Add(Bar); }
            Grid.SetColumn(col, 1);
            Root.Children.Add(Chip); Root.Children.Add(col);
            Tone("Success");
        }

        /// <summary>Chip and bar take the state's colour: green fine, amber busy, red tight.</summary>
        public void Tone(string key)
        {
            _icon.SetResourceReference(TextBlock.ForegroundProperty, key);
            Bar?.SetResourceReference(ForegroundProperty, key);
            var soft = (Application.Current.TryFindResource(key) as SolidColorBrush)?.Color ?? Colors.Gray;
            Chip.Background = new SolidColorBrush(Color.FromArgb(0x26, soft.R, soft.G, soft.B));
        }
    }

    internal DesktopCard()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        Cpu.Sample(); // the first reading only sets the baseline
        Title = Loc.T("Kestrel card", "Kestrel kartı");

        var hide = new Button { Content = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 10, Padding = new(6, 2, 6, 2),
            Background = Brushes.Transparent, BorderThickness = new(0), ToolTip = Loc.T("Hide until next sign-in", "Sonraki oturuma kadar gizle") };
        System.Windows.Automation.AutomationProperties.SetName(hide, (string)hide.ToolTip);
        hide.Click += (_, _) => Close();
        // No title row: the card is its figures. The gear and close float in the top corner, shown on hover.
        var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, -2, -2, 0) };
        var gear = new Button { Content = "\uE713", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Padding = new(6, 2, 6, 2),
            Background = Brushes.Transparent, BorderThickness = new(0), ToolTip = Loc.T("Choose what the card shows", "Kartta neyin görüneceğini seç") };
        System.Windows.Automation.AutomationProperties.SetName(gear, (string)gear.ToolTip);
        gear.Click += (_, _) => { var m = Menu(); m.PlacementTarget = gear; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; };
        head.Children.Add(gear);
        head.Children.Add(hide);
        // The gear and the close button show only while the pointer is on the card (or a key brings focus to them):
        // at rest the card is just its figures.
        var controls = new[] { gear, hide };
        void ShowControls(bool on)
        {
            foreach (var b in controls)
                if (Kestrel.Controls.Motion.On) b.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(150)));
                else { b.BeginAnimation(OpacityProperty, null); b.Opacity = on ? 1 : 0; }
        }
        foreach (var b in controls) b.Opacity = 0;
        MouseEnter += (_, _) => ShowControls(true);
        MouseLeave += (_, _) => ShowControls(IsKeyboardFocusWithin);
        IsKeyboardFocusWithinChanged += (_, _) => ShowControls(IsKeyboardFocusWithin || IsMouseOver);
        _rows.Margin = new(0, -6, 0, 0); // the first row starts at the top edge, not below a header
        var stack = new Grid { Children = { _rows, head } };
        var border = new Border { CornerRadius = new(12), Padding = new(14, 8, 14, 14), Margin = new(8), Child = stack, BorderThickness = new(1), Cursor = Cursors.Hand,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.2 } };
        border.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        Content = border;


        // Drag to move; a click without moving opens Kestrel.
        Point down = default;
        border.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); if (Flag("locked")) return; DragMove(); Snap(); SavePlace(); };
        // A new size (layout, figures) or a changed screen (resolution, monitor unplugged): pull the card back into view.
        SizeChanged += (_, _) => KeepOnScreen();
        // Unless pinned on top, the card lives on the desktop: behind every window, even after a click or a drag,
        // so it never has to be pushed back by hand.
        SourceInitialized += (_, _) =>
        {
            var src = (System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)!;
            src.AddHook(StayBehind);
            if (!Topmost) SetWindowPos(src.Handle, HwndBottom, 0, 0, 0, 0, NoMoveSizeActivate);
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(ApplyLayout);
        _surface = border;
        ApplyLook();
        border.MouseRightButtonUp += (_, e) => { var m = Menu(); m.PlacementTarget = border; m.IsOpen = true; e.Handled = true; };
        border.MouseLeftButtonUp += (_, e) => { if ((e.GetPosition(this) - down).Length < 3) OpenKestrel(); SavePlace(); };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) OpenKestrel(); };

        LoadPlace();
        _timer.Tick += (_, _) => Refresh();
        Loaded += async (_, _) =>
        {
            Arrange();
            _timer.Start();
            var r = await Task.Run(() => Core.Boot.BootHistory.Read(10));
            if (r.LastMeasured is { } b)
            {
                _bootRow.Value.Text = Format.Seconds(b.TotalMs);
                bool slow = b.TotalMs > 60_000;
                _bootRow.Note.Text = slow ? Loc.T("slow", "yavaş") : Loc.T("quick", "hızlı");
                _bootRow.Tone(slow ? "Caution" : "Success");
            }
            else { _bootRow.Value.Text = "—"; _bootRow.Note.Text = Loc.T("not measured", "ölçülmedi"); }
        };
    }

    void Refresh()
    {
        var m = MemoryInfo.Read();
        _memRow.Value.Text = $"%{m.UsedFraction * 100:0}";
        if (!Loc.IsTurkish) _memRow.Value.Text = $"{m.UsedFraction * 100:0}%";
        _memRow.Bar!.Value = m.UsedFraction;
        _memRow.Tone(m.Pressure switch { MemoryPressure.Tight => "Critical", MemoryPressure.Busy => "Caution", _ => "Success" });
        _memRow.Note.Text = m.Pressure switch
        {
            MemoryPressure.Tight => Loc.T("tight · click", "sıkışık · tıkla"),
            MemoryPressure.Busy => Loc.T($"busy · {Format.Bytes((long)m.Available)} free", $"yoğun · {Format.Bytes((long)m.Available)} boş"),
            _ => Loc.T($"{Format.Bytes((long)m.Available)} free", $"{Format.Bytes((long)m.Available)} boş"),
        };
        var (free, size) = SystemState.SystemDrive();
        var drive = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\') ?? "C:";
        if (size > 0)
        {
            double used = 1 - (double)free / size;
            _diskRow.Label.Text = Loc.T($"Disk {drive}", $"{drive} sürücüsü");
            _diskRow.Value.Text = Format.Bytes(free);
            _diskRow.Value.Text = Loc.T($"{Format.Bytes(free)} free", $"{Format.Bytes(free)} boş");
            _diskRow.Note.Text = Loc.T($"{used * 100:0}% full", $"%{used * 100:0} dolu");
            _diskRow.Bar!.Value = used;
            _diskRow.Tone(free < 10L << 30 ? "Critical" : used > 0.9 ? "Caution" : "Success");
        }
        // Processor: share of time busy since the last tick (5 s), from GetSystemTimes; no counters, no WMI.
        if (Cpu.Sample() is { } busy)
        {
            _cpuRow.Value.Text = Loc.IsTurkish ? $"%{busy * 100:0}" : $"{busy * 100:0}%";
            _cpuRow.Bar!.Value = busy;
            _cpuRow.Note.Text = busy > 0.85 ? Loc.T("very busy", "çok yoğun") : busy > 0.5 ? Loc.T("busy", "yoğun") : Loc.T("calm", "sakin");
            _cpuRow.Tone(busy > 0.85 ? "Critical" : busy > 0.5 ? "Caution" : "Success");
        }
        RefreshGpu();
        // Time since restart: many slow-downs are just a PC that hasn't restarted in weeks (fast startup doesn't count as one).
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _upRow.Value.Text = up.TotalDays >= 1 ? Loc.T($"{(int)up.TotalDays} d {up.Hours} h", $"{(int)up.TotalDays} gün {up.Hours} sa")
                          : up.TotalHours >= 1 ? Loc.T($"{up.Hours} h {up.Minutes} min", $"{up.Hours} sa {up.Minutes} dk")
                          : Loc.T($"{up.Minutes} min", $"{up.Minutes} dk");
        _upRow.Note.Text = up.TotalDays >= 7 ? Loc.T("restart soon", "yeniden başlat") : "";
        _upRow.Tone(up.TotalDays >= 7 ? "Caution" : "Success");
        System.Windows.Automation.AutomationProperties.SetName(this, string.Join(". ", new[] { _memRow, _diskRow, _bootRow }
            .Where(r => r.Root.Visibility == Visibility.Visible && r.Value.Text.Length > 0).Select(r => $"{r.Label.Text} {r.Value.Text} {r.Note.Text}")));
    }

    static class Cpu
    {
        static ulong _idle, _total;

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

        /// <summary>Busy share since the previous call; null on the first call.</summary>
        public static double? Sample()
        {
            if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
            ulong total = kernel + user; // kernel time includes idle
            double? r = _total == 0 || total == _total ? null : 1 - (double)(idle - _idle) / (total - _total);
            _idle = idle; _total = total;
            return r is { } v ? Math.Clamp(v, 0, 1) : null;
        }
    }

    void OpenKestrel()
    {
        var page = MemoryInfo.Read().Pressure == MemoryPressure.Relaxed ? "overview" : "memory";
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--page {page}") { UseShellExecute = false }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    static string PlaceFile => AppData.File("card.txt");

    void LoadPlace()
    {
        var wa = SystemParameters.WorkArea;
        Left = wa.Right - 260 - 16; Top = wa.Top + 16;
        try
        {
            var p = File.ReadAllText(PlaceFile).Split(',');
            if (p.Length == 2 && double.TryParse(p[0], System.Globalization.CultureInfo.InvariantCulture, out var l) && double.TryParse(p[1], System.Globalization.CultureInfo.InvariantCulture, out var t)
                // A card snapped flush to an edge is saved 8 px past it (its shadow margin): that is still on screen.
                && l >= SystemParameters.VirtualScreenLeft - 8 && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 40
                && t >= SystemParameters.VirtualScreenTop - 8 && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40)
            { Left = l; Top = t; }
        }
        catch (IOException) { }
    }

    void SavePlace()
    {
        try { File.WriteAllText(PlaceFile, FormattableString.Invariant($"{Left},{Top}")); } catch (IOException) { }
    }
}
