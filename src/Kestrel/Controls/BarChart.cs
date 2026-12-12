using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Kestrel.Controls;

/// <summary>Simple column chart: oldest left, newest right, a dashed average line. Values carry their
/// own labels for screen readers via the automation name.</summary>
public sealed class BarChart : FrameworkElement
{
    public IReadOnlyList<(string label, double value, bool highlight)> Items { get; private set; } = [];
    public Func<double, string> FormatValue { get; set; } = v => v.ToString("0");
    public double? Average { get; private set; }
    /// <summary>Bars above this are drawn at full height with an arrow, so one outlier doesn't
    /// flatten every other bar.</summary>
    public double? Cap { get; private set; }

    public BarChart() { MinHeight = 160; }

    public void SetData(IReadOnlyList<(string label, double value, bool highlight)> items, string name, double? reference = null, double? cap = null)
    {
        Items = items;
        Average = reference ?? (items.Count > 0 ? items.Average(i => i.value) : null);
        Cap = cap;
        AutomationProperties.SetName(this, name);
        ToolTip = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (Items.Count == 0) return;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var sub = (TryFindResource("TextFillColorSecondaryBrush") as Brush) ?? Brushes.Gray;
        var bar = (TryFindResource("AccentSoft") as Brush) ?? Brushes.Orange;
        var hot = (TryFindResource("Accent") as Brush) ?? Brushes.Orange;
        var grid = (TryFindResource("CardStrokeColorDefaultBrush") as Brush) ?? Brushes.Gray;
        var face = new Typeface("Segoe UI");

        double labelH = 20, top = 18, h = ActualHeight - labelH - top, w = ActualWidth;
        double top0 = Cap is { } c ? Math.Min(Items.Max(i => i.value), c) : Items.Max(i => i.value);
        double max = Math.Max(top0, 1) * 1.1;
        double slot = w / Items.Count, bw = Math.Clamp(slot * 0.62, 4, 36);
        int every = Math.Max(1, (int)Math.Ceiling(Items.Count / Math.Max(1, w / 56)));

        dc.DrawLine(new Pen(grid, 1), new Point(0, top + h + 0.5), new Point(w, top + h + 0.5));
        for (int i = 0; i < Items.Count; i++)
        {
            var (label, value, highlight) = Items[i];
            bool clipped = Cap is { } cp && value > cp;
            double bh = Math.Max(2, Math.Min(value, max / 1.1) / max * h);
            double x = i * slot + (slot - bw) / 2;
            dc.DrawRoundedRectangle(highlight ? hot : bar, null, new Rect(x, top + h - bh, bw, bh), 3, 3);
            if (highlight || i == Items.Count - 1 || clipped)
            {
                var t = new FormattedText((clipped ? "↑ " : "") + FormatValue(value), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 11, sub, dpi);
                dc.DrawText(t, new Point(Math.Clamp(x + bw / 2 - t.Width / 2, 0, w - t.Width), top + h - bh - t.Height - 2));
            }
            if (i % every == 0 || i == Items.Count - 1)
            {
                var t = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 11, sub, dpi);
                dc.DrawText(t, new Point(Math.Clamp(x + bw / 2 - t.Width / 2, 0, w - t.Width), top + h + 4));
            }
        }
        if (Average is { } avg)
        {
            double y = top + h - avg / max * h;
            dc.DrawLine(new Pen(sub, 1) { DashStyle = DashStyles.Dash }, new Point(0, y), new Point(w, y));
        }
    }
}
