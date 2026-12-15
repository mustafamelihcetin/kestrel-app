using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Kestrel.Controls;

/// <summary>Where a search result lands: the row scrolls to the middle of the view and a thin amber outline
/// fades in around it, holds a moment and fades away. Nothing to dismiss; still (no fade) when Windows' animations are off.</summary>
public static class Spotlight
{
    /// <summary>Runs once the page has been laid out, so the row exists and has its size.</summary>
    public static void Show(Func<FrameworkElement?> find) =>
        Application.Current.Dispatcher.BeginInvoke(() => { if (find() is { } el) Show(el); }, DispatcherPriority.ContextIdle);

    public static void Show(FrameworkElement el)
    {
        Center(el);
        var layer = AdornerLayer.GetAdornerLayer(el);
        if (layer is null) return;
        var ring = new Ring(el) { IsHitTestVisible = false };
        layer.Add(ring);
        el.Focus();
        if (!SystemParameters.ClientAreaAnimation)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            t.Tick += (_, _) => { t.Stop(); layer.Remove(ring); };
            t.Start();
            return;
        }
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), new CubicEase()));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1600))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2300)), new CubicEase()));
        fade.Completed += (_, _) => layer.Remove(ring);
        ring.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>Scrolls the nearest ScrollViewer so the element sits in the middle, not at the very edge.</summary>
    static void Center(FrameworkElement el)
    {
        DependencyObject? d = el;
        while (d is not null and not ScrollViewer) d = VisualTreeHelper.GetParent(d);
        if (d is not ScrollViewer sv) { el.BringIntoView(); return; }
        var top = el.TransformToAncestor(sv).Transform(new Point(0, 0)).Y + sv.VerticalOffset;
        sv.ScrollToVerticalOffset(Math.Max(0, top - (sv.ViewportHeight - el.ActualHeight) / 2));
    }

    /// <summary>The row an ItemsControl made for <paramref name="item"/>, anywhere below <paramref name="root"/>.</summary>
    public static FrameworkElement? RowFor(DependencyObject root, object item)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is ContentPresenter cp && ReferenceEquals(cp.Content, item)) return cp;
            if (RowFor(c, item) is { } hit) return hit;
        }
        return null;
    }

    sealed class Ring(UIElement el) : Adorner(el)
    {
        protected override void OnRender(DrawingContext dc)
        {
            var accent = (Application.Current.TryFindResource("Accent") as SolidColorBrush)?.Color ?? Colors.Orange;
            var r = new Rect(AdornedElement.RenderSize);
            r.Inflate(3, 3);
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x14, accent.R, accent.G, accent.B)),
                new Pen(new SolidColorBrush(accent), 1.5), r, 10, 10);
        }
    }
}
