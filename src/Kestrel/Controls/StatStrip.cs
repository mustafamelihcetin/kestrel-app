using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Kestrel.Controls;

/// <summary>Colour roles for a stat or an icon tile; each maps to a status brush in Tokens.xaml.</summary>
public enum Tone { Accent, Success, Info, Caution, Critical, Neutral }

/// <summary>One figure at the top of a page: a tinted icon tile, the number, what it counts,
/// and optionally how full it is (0–1) as a thin bar.</summary>
public sealed record Stat(string Glyph, string Value, string Label, Tone Tone = Tone.Accent, double? Fraction = null);

/// <summary>A page's key figures as one quiet line ("5 start with Windows · 35 off · 7 unsigned"): the same facts as
/// the old row of cards, without four boxes competing with the list below. A warning figure gets its colour.</summary>
public sealed class StatStrip : WrapPanel
{
    public StatStrip()
    {
        Margin = new Thickness(0, 10, 0, 0);
    }

    public void Set(IReadOnlyList<Stat> stats)
    {
        Children.Clear();
        Visibility = stats.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        var secondary = Application.Current.TryFindResource("TextFillColorSecondaryBrush") as Brush;
        for (int i = 0; i < stats.Count; i++)
        {
            var s = stats[i];
            var t = new TextBlock { FontSize = 13, Margin = new Thickness(0, 0, 0, 2), Foreground = secondary };
            bool warn = s.Tone is Tone.Caution or Tone.Critical && s.Value is not ("0" or "0/0");
            t.Inlines.Add(new System.Windows.Documents.Run(s.Value) { FontWeight = FontWeights.SemiBold, Foreground = warn ? BrushFor(s.Tone) : Application.Current.TryFindResource("TextFillColorPrimaryBrush") as Brush });
            t.Inlines.Add(new System.Windows.Documents.Run(" " + s.Label));
            if (i < stats.Count - 1) t.Inlines.Add(new System.Windows.Documents.Run("   ·   "));
            System.Windows.Automation.AutomationProperties.SetName(t, $"{s.Value} {s.Label}");
            Children.Add(t);
        }
    }

    public static Brush BrushFor(Tone t) =>
        Application.Current.TryFindResource(t switch
        {
            Tone.Success => "Success", Tone.Info => "Info", Tone.Caution => "Caution", Tone.Critical => "Critical",
            Tone.Neutral => "TextFillColorSecondaryBrush", _ => "Accent",
        }) as Brush ?? Brushes.Gray;

    /// <summary>A rounded square with a soft tint of the tone and the glyph in full colour.</summary>
    public static Border Tile(string glyph, Tone tone, double size = 36)
    {
        var fg = BrushFor(tone);
        var bg = fg is SolidColorBrush s ? new SolidColorBrush(s.Color) { Opacity = 0.16 } : Brushes.Transparent;
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 4.5), Background = bg,
            Child = new TextBlock
            {
                Text = glyph, Foreground = fg, FontSize = size * 0.47, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
            },
        };
    }
}
