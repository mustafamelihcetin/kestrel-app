using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Kestrel.Controls;

/// <summary>Small motions that make figures feel alive. All of them stand still when Windows'
/// animation effects are off (WCAG 2.3.3): the final value is simply shown.</summary>
public static class Motion
{
    public static bool On => SystemParameters.ClientAreaAnimation;

    /// <summary>Counts a figure up from its last value (or 0) to <paramref name="to"/> in about 450 ms, easing out.</summary>
    public static void CountTo(TextBlock tb, double to, Func<double, string> format, int ms = 450)
    {
        double from = tb.Tag is double d ? d : 0;
        tb.Tag = to;
        if (!On || Math.Abs(to - from) < 1e-9) { tb.Text = format(to); return; }
        var start = DateTime.UtcNow;
        EventHandler? step = null;
        step = (_, _) =>
        {
            double t = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / ms);
            double e = 1 - Math.Pow(1 - t, 3);
            tb.Text = format(from + (to - from) * e);
            if (t >= 1) CompositionTarget.Rendering -= step;
        };
        CompositionTarget.Rendering += step;
    }
}

/// <summary>A live area chart of a 0–1 value (memory in use): the newest point on the right, the line
/// gliding as values arrive, a soft fill under it. Draws itself; no chart library.</summary>
public sealed class LiveChart : FrameworkElement
{
    readonly List<double> _values = [];
    int _capacity;
    double _shift; // 0→1 while the newest point slides in
    DateTime _pushed = DateTime.MinValue;

    public LiveChart() : this(60) { }
    public LiveChart(int capacity) { _capacity = capacity; Height = 96; SnapsToDevicePixels = true; }

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(LiveChart),
        new FrameworkPropertyMetadata(Brushes.Orange, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    /// <summary>A fixed series (boot times): drawn left to right, sliding in once.</summary>
    public void SetSeries(IReadOnlyList<double> values)
    {
        if (values.Count < 2) { _values.Clear(); InvalidateVisual(); return; }
        _capacity = values.Count;
        _values.Clear();
        _values.Add(values[0]);
        _values.AddRange(values.Select(v => Math.Clamp(v, 0, 1)));
        _pushed = DateTime.UtcNow; _shift = 0;
        if (Motion.On) { CompositionTarget.Rendering -= Tick; CompositionTarget.Rendering += Tick; } else { _shift = 1; InvalidateVisual(); }
    }

    public void Push(double v)
    {
        v = Math.Clamp(v, 0, 1);
        if (_values.Count == 0) for (int i = 0; i < _capacity; i++) _values.Add(v); // a flat start, not a ramp from zero
        _values.Add(v);
        if (_values.Count > _capacity + 1) _values.RemoveAt(0);
        _pushed = DateTime.UtcNow;
        if (Motion.On) { CompositionTarget.Rendering -= Tick; CompositionTarget.Rendering += Tick; }
        else { _shift = 1; InvalidateVisual(); }
    }

    void Tick(object? s, EventArgs e)
    {
        _shift = Math.Min(1, (DateTime.UtcNow - _pushed).TotalMilliseconds / 700);
        InvalidateVisual();
        if (_shift >= 1) CompositionTarget.Rendering -= Tick;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0 || _values.Count < 2) return;
        var grid = new Pen(new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), 1);
        for (int i = 1; i < 4; i++) dc.DrawLine(grid, new Point(0, h * i / 4), new Point(w, h * i / 4));

        int n = _values.Count;
        const double pad = 10; // room for the newest point's dot
        double step = (w - pad) / (_capacity - 1);
        var pts = new List<Point>(n);
        for (int i = 0; i < n; i++)
            pts.Add(new Point((i - (n - _capacity)) * step - _shift * step + step, h - 4 - _values[i] * (h - 8)));

        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(pts[0], false, false);
            for (int i = 1; i < n; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double mx = (a.X + b.X) / 2;
                g.BezierTo(new Point(mx, a.Y), new Point(mx, b.Y), b, true, true);
            }
        }
        line.Freeze();
        var fill = new StreamGeometry();
        using (var g = fill.Open())
        {
            g.BeginFigure(new Point(pts[0].X, h), true, true);
            g.LineTo(pts[0], false, false);
            for (int i = 1; i < n; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double mx = (a.X + b.X) / 2;
                g.BezierTo(new Point(mx, a.Y), new Point(mx, b.Y), b, false, true);
            }
            g.LineTo(new Point(pts[^1].X, h), false, false);
        }
        var c = (Stroke as SolidColorBrush)?.Color ?? Colors.Orange;
        var grad = new LinearGradientBrush(Color.FromArgb(90, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B), 90);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawGeometry(grad, null, fill);
        dc.DrawGeometry(null, new Pen(Stroke, 2) { LineJoin = PenLineJoin.Round }, line);
        dc.DrawEllipse(Stroke, null, pts[^1], 4, 4);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(60, c.R, c.G, c.B)), null, pts[^1], 9, 9);
        dc.Pop();
    }
}

/// <summary>A ring split into coloured parts (what makes up a total) that sweeps open when it gets new data.</summary>
public sealed class Donut : FrameworkElement
{
    IReadOnlyList<(double value, Brush brush)> _parts = [];
    double _progress = 1;

    public Donut() { Width = Height = 120; }

    public void Set(IReadOnlyList<(double value, Brush brush)> parts)
    {
        _parts = parts;
        if (!Motion.On) { _progress = 1; InvalidateVisual(); return; }
        var start = DateTime.UtcNow;
        EventHandler? step = null;
        step = (_, _) =>
        {
            double t = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / 800);
            _progress = 1 - Math.Pow(1 - t, 3);
            InvalidateVisual();
            if (t >= 1) CompositionTarget.Rendering -= step;
        };
        CompositionTarget.Rendering += step;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight), thick = size * 0.12;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        double r = (size - thick) / 2;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), thick), center, r, r);
        double total = _parts.Sum(p => p.value);
        if (total <= 0) return;
        double angle = -90, gap = _parts.Count > 1 ? 3 : 0;
        foreach (var (value, brush) in _parts)
        {
            double sweep = value / total * 360 * _progress;
            if (sweep - gap > 0.5) DrawArc(dc, center, r, angle + gap / 2, sweep - gap, new Pen(brush, thick) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat });
            angle += sweep;
        }
    }

    static void DrawArc(DrawingContext dc, Point c, double r, double startDeg, double sweepDeg, Pen pen)
    {
        if (sweepDeg >= 359.9) { dc.DrawEllipse(null, pen, c, r, r); return; }
        Point P(double deg) => new(c.X + r * Math.Cos(deg * Math.PI / 180), c.Y + r * Math.Sin(deg * Math.PI / 180));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(P(startDeg), false, false);
            ctx.ArcTo(P(startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise, true, false);
        }
        dc.DrawGeometry(null, pen, g);
    }
}

/// <summary>A thin bar split into parts (on / delayed / off) that grows in from the left.</summary>
public sealed class SplitBar : FrameworkElement
{
    IReadOnlyList<(double value, Brush brush)> _parts = [];
    double _progress = 1;

    public SplitBar() { Height = 8; }

    public void Set(IReadOnlyList<(double value, Brush brush)> parts)
    {
        _parts = parts;
        if (!Motion.On) { _progress = 1; InvalidateVisual(); return; }
        var start = DateTime.UtcNow;
        EventHandler? step = null;
        step = (_, _) =>
        {
            double t = Math.Min(1, (DateTime.UtcNow - start).TotalMilliseconds / 700);
            _progress = 1 - Math.Pow(1 - t, 3);
            InvalidateVisual();
            if (t >= 1) CompositionTarget.Rendering -= step;
        };
        CompositionTarget.Rendering += step;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, total = _parts.Sum(p => p.value);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), null, new Rect(0, 0, w, h), h / 2, h / 2);
        if (total <= 0) return;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w * _progress, h), h / 2, h / 2));
        double x = 0;
        foreach (var (value, brush) in _parts)
        {
            double pw = value / total * w;
            if (pw > 0) dc.DrawRectangle(brush, null, new Rect(x, 0, Math.Max(0, pw - (x + pw < w - 0.5 ? 2 : 0)), h));
            x += pw;
        }
        dc.Pop();
    }
}

/// <summary>Grey placeholder rows that breathe while a list loads: the page has its shape at once.</summary>
public sealed class Skeleton : StackPanel
{
    public Skeleton()
    {
        Margin = new Thickness(12, 8, 12, 8);
        IsHitTestVisible = false;
        var fill = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
        var rnd = new Random(7);
        for (int i = 0; i < 8; i++)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 16), Height = 34 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = fill, HorizontalAlignment = HorizontalAlignment.Left });
            var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            lines.Children.Add(new Border { Height = 11, Width = 120 + rnd.Next(140), CornerRadius = new CornerRadius(4), Background = fill, HorizontalAlignment = HorizontalAlignment.Left });
            lines.Children.Add(new Border { Height = 8, Width = 80 + rnd.Next(100), CornerRadius = new CornerRadius(4), Background = fill, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 7, 0, 0), Opacity = 0.7 });
            Grid.SetColumn(lines, 1);
            row.Children.Add(lines);
            Children.Add(row);
        }
        if (Motion.On)
            BeginAnimation(OpacityProperty, new DoubleAnimation(0.45, 1, TimeSpan.FromMilliseconds(900)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }
}
