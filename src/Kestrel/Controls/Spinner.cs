using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Kestrel.Controls;

/// <summary>Kestrel's one loading indicator: a thin accent arc turning over a faint track, Fluent-style.
/// Stands still (a quarter arc) when Windows animations are turned off.</summary>
public sealed class Spinner : Grid
{
    public static readonly DependencyProperty SizeProperty =
        DependencyProperty.Register(nameof(Size), typeof(double), typeof(Spinner), new PropertyMetadata(28.0, (d, _) => ((Spinner)d).Build()));

    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    readonly RotateTransform _turn = new();

    public Spinner()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Build();
        IsVisibleChanged += (_, _) => Animate();
        Loaded += (_, _) => Animate();
        System.Windows.Automation.AutomationProperties.SetName(this, Kestrel.Core.Loc.T("Loading", "Yükleniyor"));
    }

    void Build()
    {
        Children.Clear();
        double s = Size, t = Math.Max(2.5, s / 10);
        Width = Height = s;
        var track = new Ellipse { StrokeThickness = t };
        track.SetResourceReference(Shape.StrokeProperty, "ControlStrokeColorDefaultBrush");
        var arc = new System.Windows.Shapes.Path
        {
            StrokeThickness = t, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = _turn,
            Data = Geometry.Parse(FormattableString.Invariant($"M {s / 2},{t / 2} A {s / 2 - t / 2},{s / 2 - t / 2} 0 0 1 {s - t / 2},{s / 2}")),
        };
        arc.SetResourceReference(Shape.StrokeProperty, "Accent");
        Children.Add(track);
        Children.Add(arc);
    }

    void Animate()
    {
        if (IsVisible && SystemParameters.ClientAreaAnimation)
            _turn.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
        else
            _turn.BeginAnimation(RotateTransform.AngleProperty, null); // stop: no work while hidden
    }
}
