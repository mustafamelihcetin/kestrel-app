using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Kestrel;

/// <summary>A brief logo card while the main window is built: no fixed delay, gone the moment the window is drawn.
/// Kept under a second on most PCs (splash guidance: only as long as needed, icon + colour + one motion).</summary>
public sealed class SplashWindow : Window
{
    readonly DateTime _shown = DateTime.UtcNow;

    public SplashWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = false;
        Width = 260; Height = 220;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowActivated = false;
        Title = Kestrel.Core.AppId.Name;

        var logo = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/Assets/kestrel.png")),
            Width = 88, Height = 88, RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(1, 1),
        };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        var name = new TextBlock { Text = Kestrel.Core.AppId.Name, FontSize = 20, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 14, 0, 0) };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        var card = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new(24),
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { logo, name } },
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.25 },
            Margin = new(12),
        };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        card.BorderThickness = new(1);
        Content = card;

        // One gentle motion, like wings settling. Skipped when Windows' animation effects are off (WCAG 2.3.3).
        if (SystemParameters.ClientAreaAnimation)
        {
            var pulse = new DoubleAnimation(0.92, 1.0, TimeSpan.FromMilliseconds(700))
            { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
            logo.RenderTransform.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
            logo.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
            Opacity = 0;
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
        }
    }

    /// <summary>Fades out once the main window is on screen. A very short minimum avoids a one-frame flash.</summary>
    public async void Finish()
    {
        var left = TimeSpan.FromMilliseconds(350) - (DateTime.UtcNow - _shown);
        if (left > TimeSpan.Zero) await Task.Delay(left);
        if (!SystemParameters.ClientAreaAnimation) { Close(); return; }
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }
}
