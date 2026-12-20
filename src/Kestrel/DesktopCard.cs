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
    readonly Metric _memRow = new("\uE964", Loc.T("Memory", "Bellek"), bar: true, "memory"),
                    _diskRow = new("\uEDA2", "C:", bar: true, "disk"),
                    _bootRow = new("\uE7E8", Loc.T("Last boot", "Son açılış"), bar: false, "boot"),
                    _cpuRow = new("\uE9D9", Loc.T("Processor", "İşlemci"), bar: true, "memory"),
                    _upRow = new("\uE916", Loc.T("Up", "Açık"), bar: false, "boot"),
                    _gpuRow = new("\uE950", Loc.T("Graphics card", "Ekran kartı"), bar: true, "memory");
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
        get { try { return double.TryParse(File.ReadAllText(LookFile), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0, 1) : 1; } catch (IOException) { return 1; } }
        set { try { File.WriteAllText(LookFile, value.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch (IOException) { } }
    }

    Border? _surface;

    static string SizeFile => AppData.File("card-size.txt");

    /// <summary>The size the user picked on top of the automatic one: 0.85 small, 1 normal, 1.25 large.</summary>
    static double Size
    {
        get { try { return double.TryParse(File.ReadAllText(SizeFile), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, 0.7, 1.6) : 1; } catch (IOException) { return 1; } }
        set { try { File.WriteAllText(SizeFile, value.ToString(System.Globalization.CultureInfo.InvariantCulture)); } catch (IOException) { } }
    }

    void ApplyLook()
    {
        if (_surface is null) return;
        var c = (Application.Current.TryFindResource("SolidBackgroundFillColorBase") as Color?)
                ?? ((Application.Current.TryFindResource("SolidBackgroundFillColorBaseBrush") as SolidColorBrush)?.Color ?? Colors.Black);
        // Fully see-through keeps alpha 1, not 0: a zero-alpha pixel lets clicks fall through, and the card could not be dragged.
        _surface.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Max(1, Look * 255), c.R, c.G, c.B));
        _surface.BorderThickness = new(Look < 0.05 ? 0 : 1);
        // No effect on the figures: a shadow effect on a see-through window renders the text soft and jagged.
        // A faint wash (12%) behind them keeps them readable on light wallpaper without looking like a box.
        if (Look < 0.05) _surface.Background = new SolidColorBrush(Color.FromArgb(0x1F, c.R, c.G, c.B));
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

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);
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
            r.Width = wide ? double.NaN : 184;
            // Space only between figures, so the card's edges are even on both sides.
            r.Margin = wide ? new(0, 6, r == rows[^1] ? 0 : 24, 0) : new(0, 6, 0, 0);
        }
        bool bare = Flag("values-only");
        foreach (var m in new[] { _memRow, _diskRow, _bootRow, _cpuRow, _upRow, _gpuRow }) m.ValuesOnly(bare);
        // Grows with the screen: sized for a 1080-line screen, scaled up on bigger ones that run at low Windows scaling
        // (a 4K or 8K panel at 100%), times the size the user picked.
        if (_surface is not null)
        {
            double k = Math.Clamp(wa.Height / 1040, 1, 4) * Size;
            _surface.LayoutTransform = Math.Abs(k - 1) < 0.01 ? Transform.Identity : new ScaleTransform(k, k);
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
        var bare = new MenuItem { Header = Loc.T("Values only", "Yalnız değerler"), IsCheckable = true, IsChecked = Flag("values-only") };
        bare.Click += (_, _) => { Flag("values-only", bare.IsChecked); ApplyLayout(); };
        m.Items.Add(bare);
        m.Items.Add(new Separator());
        m.Items.Add(new MenuItem { Header = Loc.T("Size", "Boyut"), IsEnabled = false });
        foreach (var (k, en, tr) in new[] { (0.85, "Small", "Küçük"), (1.0, "Normal", "Normal"), (1.25, "Large", "Büyük") })
        {
            var item = new MenuItem { Header = Loc.T(en, tr), IsCheckable = true, IsChecked = Math.Abs(Size - k) < 0.01 };
            item.Click += (_, _) => { Size = k; ApplyLayout(); };
            m.Items.Add(item);
        }
        m.Items.Add(new Separator());
        m.Items.Add(new MenuItem { Header = Loc.T("Look", "Görünüm"), IsEnabled = false });
        foreach (var (op, en, tr) in new[] { (1.0, "Solid", "Opak"), (0.6, "Slightly see-through", "Hafif saydam"), (0.0, "See-through", "Saydam") })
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
        _single = new Mutex(true, Kestrel.Core.AppId.Name + ".Card." + Environment.UserName, out bool first);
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
        public readonly Grid Root = new() { Margin = new(0, 6, 0, 0), Background = Brushes.Transparent };
        public readonly TextBlock Value = new() { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new(10, 0, 0, 0) };
        public readonly TextBlock Note = new() { FontSize = 12 };
        public readonly Border Chip = new() { Width = 16, Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _icon = new() { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        public readonly ProgressBar? Bar;
        public readonly TextBlock Label;
        readonly TextBlock _tipName = new() { FontWeight = FontWeights.SemiBold, Visibility = Visibility.Collapsed };

        readonly string _glyph;

        /// <summary>The page in Kestrel that explains this figure: clicking the row opens it.</summary>
        public Metric(string glyph, string label, bool bar, string page)
        {
            _glyph = glyph; Root.Tag = page;
            _icon.Text = glyph; Chip.Child = _icon;
            System.Windows.Documents.Typography.SetNumeralAlignment(Value, FontNumeralAlignment.Tabular); // figures don't jump as they change
            Label = new TextBlock { Text = label, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Label.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            Value.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
            Note.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
            // One line per figure: icon, label, value. The plain-words note moves to the tooltip, so the card stays small.
            Value.VerticalAlignment = VerticalAlignment.Top; Label.VerticalAlignment = VerticalAlignment.Top; Chip.VerticalAlignment = VerticalAlignment.Top; Chip.Margin = new(0, 1, 8, 0);
            _tipName.Text = label;
            Root.ToolTip = new StackPanel { Children = { _tipName, Note } };
            Root.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            Root.ColumnDefinitions.Add(new());
            Root.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            Grid.SetColumn(Label, 1); Grid.SetColumn(Value, 2);
            Root.Children.Add(Chip); Root.Children.Add(Label); Root.Children.Add(Value);
            if (bar)
            {
                Bar = new ProgressBar { Maximum = 1, Height = 2, MinHeight = 2, Margin = new(24, 4, 0, 0), Focusable = false };
                // Kept for its value only, not drawn: the icon's colour already tells the state, and a bar doubled the card's height.
            }
            Tone("Success");
        }

        /// <summary>Values only: the label goes (its name stays in the tooltip) and the icon grows to carry the meaning alone.</summary>
        public void ValuesOnly(bool on)
        {
            Label.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            _icon.FontSize = on ? 16 : 12;
            Chip.Width = on ? 20 : 16;
            Chip.Margin = on ? new(0, -1, 4, 0) : new(0, 1, 8, 0);
            Value.Margin = new(on ? 2 : 10, 0, 0, 0);
            Grid.SetColumn(Value, on ? 1 : 2);
            _tipName.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>Chip and bar take the state's colour: green fine, amber busy, red tight. Red also swaps the icon for a
        /// warning sign, so the state doesn't rest on colour alone (WCAG 1.4.1).</summary>
        public void Tone(string key)
        {
            _icon.Text = key == "Critical" ? "\uE7BA" : _glyph;
            _icon.SetResourceReference(TextBlock.ForegroundProperty, key);
            Bar?.SetResourceReference(ForegroundProperty, key);
            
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
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var gear = new Button { Content = "\uE713", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Padding = new(6, 2, 6, 2),
            Background = Brushes.Transparent, BorderThickness = new(0), ToolTip = Loc.T("Choose what the card shows", "Kartta neyin görüneceğini seç") };
        System.Windows.Automation.AutomationProperties.SetName(gear, (string)gear.ToolTip);
        gear.Click += (_, _) => { var m = Menu(); m.PlacementTarget = gear; m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; m.IsOpen = true; };
        // Fluent buttons are at least 32 px tall; these float over the figures and must not stretch the card.
        foreach (var b in new[] { gear, hide }) { b.MinHeight = 0; b.MinWidth = 0; b.Height = 20; b.VerticalContentAlignment = VerticalAlignment.Center; }
        head.Children.Add(gear);
        head.Children.Add(hide);
        // The gear and the close button show only while the pointer is on the card (or a key brings focus to them):
        // at rest the card is just its figures.
        // The controls sit in a small pill astride the card's top edge, so on hover they never cover a figure
        // and the card needs no extra room for them.
        var pill = new Border { Child = head, CornerRadius = new(10), BorderThickness = new(1), Padding = new(2, 0, 2, 0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, -19, -4, 0), IsHitTestVisible = true };
        pill.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorTertiaryBrush");
        pill.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        var controls = new UIElement[] { pill };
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
        var stack = new Grid { Children = { _rows, pill } };
        var border = new Border { CornerRadius = new(10), Padding = new(12, 8, 12, 8), Margin = new(8, 14, 8, 8), Child = stack, BorderThickness = new(1), Cursor = Cursors.Hand,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.2 } };
        border.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        Content = border;


        // A press that moves past Windows' own drag distance moves the card; one that doesn't is a click and opens the page
        // behind the figure under the pointer. Kept apart, so a drag never opens Kestrel and a click never nudges the card.
        Point down = default; bool pressed = false;
        border.MouseLeftButtonDown += (_, e) => { down = e.GetPosition(this); pressed = true; border.CaptureMouse(); };
        border.MouseMove += (_, e) =>
        {
            if (!pressed || e.LeftButton != MouseButtonState.Pressed || Flag("locked")) return;
            var by = e.GetPosition(this) - down;
            if (Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            pressed = false;
            border.ReleaseMouseCapture();
            DragMove(); Snap(); SavePlace();
        };
        border.LostMouseCapture += (_, _) => { if (Mouse.LeftButton != MouseButtonState.Pressed) pressed = false; };
        // A new size (layout, figures) or a changed screen (resolution, monitor unplugged): pull the card back into view.
        SizeChanged += (_, _) => KeepOnScreen();
        // Unless pinned on top, the card lives on the desktop: behind every window, even after a click or a drag,
        // so it never has to be pushed back by hand.
        SourceInitialized += (_, _) =>
        {
            var src = (System.Windows.Interop.HwndSource)PresentationSource.FromVisual(this)!;
            src.AddHook(StayBehind);
            // A tool window: part of the desktop, so it stays out of Alt+Tab and Win+Tab.
            const int GWL_EXSTYLE = -20, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
            SetWindowLong(src.Handle, GWL_EXSTYLE, (GetWindowLong(src.Handle, GWL_EXSTYLE) | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);
            if (!Topmost) SetWindowPos(src.Handle, HwndBottom, 0, 0, 0, 0, NoMoveSizeActivate);
        };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(ApplyLayout);
        _surface = border;
        // Crisp text on a see-through window: grayscale smoothing (ClearType needs an opaque background) on whole pixels.
        TextOptions.SetTextRenderingMode(border, TextRenderingMode.Grayscale);
        UseLayoutRounding = true;
        ApplyLook();
        ApplyLayout();
        border.MouseRightButtonUp += (_, e) => { var m = Menu(); m.PlacementTarget = border; m.IsOpen = true; e.Handled = true; };
        border.MouseLeftButtonUp += (_, e) =>
        {
            bool click = pressed;
            pressed = false;
            border.ReleaseMouseCapture();
            if (click && new Rect(border.RenderSize).Contains(e.GetPosition(border))) OpenKestrel(PageAt(e.GetPosition(_rows)));
        };
        KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) OpenKestrel(); };

        LoadPlace();
        _timer.Tick += (_, _) => Refresh();
        // Nobody can see the card on a locked screen: no reading until the user is back.
        Microsoft.Win32.SystemEvents.SessionSwitch += (_, e) => Dispatcher.BeginInvoke(() =>
        {
            if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) _timer.Stop();
            else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) { Refresh(); _timer.Start(); }
        });
        Loaded += (_, _) => { Arrange(); _timer.Start(); };
    }

    bool _bootRead;

    /// <summary>Last boot doesn't change while the card runs: read once, and only if the card shows it.</summary>
    async void ReadBoot()
    {
        if (_bootRead || _bootRow.Root.Parent is null) return;
        _bootRead = true;
        try
        {
            var r = await Task.Run(() => Core.Boot.BootHistory.Read(10));
            if (r.LastMeasured is { } b)
            {
                _bootRow.Value.Text = Format.Seconds(b.TotalMs);
                bool slow = b.TotalMs > 60_000;
                _bootRow.Note.Text = slow ? Loc.T("slow", "yavaş") : Loc.T("quick", "hızlı");
                _bootRow.Tone(slow ? "Caution" : "Success");
            }
            else { _bootRow.Value.Text = "—"; _bootRow.Note.Text = Loc.T("not measured", "ölçülmedi"); }
            Announce();
        }
        catch (Exception ex) { ErrorLog.Write(ex, "Card boot"); _bootRow.Value.Text = "—"; }
    }

    /// <summary>The page behind the figure at this point; next to the figures, the one that needs attention most.</summary>
    string? PageAt(Point p) => _rows.Children.OfType<Grid>()
        .FirstOrDefault(g => new Rect(g.TranslatePoint(default, _rows), g.RenderSize).Contains(p))?.Tag as string;

    /// <summary>What a screen reader says: exactly the figures on the card, in their order.</summary>
    void Announce() => System.Windows.Automation.AutomationProperties.SetName(this, string.Join(". ", Choices.Select(c => Row(c.Id))
        .Where(r => r.Root.Parent is not null && r.Value.Text.Length > 0).Select(r => $"{r.Label.Text} {r.Value.Text} {r.Note.Text}".Trim())));

    [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    /// <summary>A full-screen game, film or presentation is on: the card is out of sight, so it must not cost anything.</summary>
    static bool FullScreen => SHQueryUserNotificationState(out int s) == 0 && s is (2 or 3 or 4); // busy, Direct3D full screen, presentation

    void Refresh()
    {
        if (FullScreen && _memRow.Value.Text.Length > 0) return;
        ReadBoot();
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
            _diskRow.Note.Text = Loc.T($"{Format.Bytes(free)} free · {used * 100:0}% full", $"{Format.Bytes(free)} boş · %{used * 100:0} dolu");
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
        Announce();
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

    void OpenKestrel(string? page = null)
    {
        page ??= MemoryInfo.Read().Pressure == MemoryPressure.Relaxed ? "overview" : "memory";
        if (App.AskRunning(page)) return; // already open or by the clock: it shows the page at once
        try { Process.Start(new ProcessStartInfo(AppData.LaunchPath, $"--page {page}") { UseShellExecute = false }); }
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
