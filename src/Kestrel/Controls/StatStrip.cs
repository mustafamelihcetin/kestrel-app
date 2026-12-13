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

/// <summary>A row of 2–4 small summary cards. Gives each page a glanceable picture without adding chrome.</summary>
public sealed class StatStrip : UniformGrid
{
    public StatStrip()
    {
        Rows = 1;
        Margin = new Thickness(0, 16, 0, 0);
    }

    public void Set(IReadOnlyList<Stat> stats)
    {
        Children.Clear();
        Columns = Math.Max(1, stats.Count);
        Visibility = stats.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        for (int i = 0; i < stats.Count; i++) Children.Add(Card(stats[i], last: i == stats.Count - 1));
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

    static Border Card(Stat s, bool last)
    {
        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = s.Value, FontSize = 20, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock
        {
            Text = s.Label, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = Application.Current.TryFindResource("TextFillColorSecondaryBrush") as Brush,
        });
        var row = new DockPanel();
        var tile = Tile(s.Glyph, s.Tone);
        DockPanel.SetDock(tile, Dock.Left);
        row.Children.Add(tile);
        row.Children.Add(text);

        var body = new StackPanel();
        body.Children.Add(row);
        if (s.Fraction is double f)
        {
            var track = new Grid { Height = 4, Margin = new Thickness(0, 12, 0, 0) };
            var fill = BrushFor(s.Tone);
            track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = fill is SolidColorBrush b ? new SolidColorBrush(b.Color) { Opacity = 0.16 } : Brushes.Transparent });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(f, 0, 1), GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - Math.Clamp(f, 0, 1), GridUnitType.Star) });
            var bar = new Border { CornerRadius = new CornerRadius(2), Background = fill };
            Grid.SetColumnSpan(track.Children[0], 2);
            track.Children.Add(bar);
            body.Children.Add(track);
        }
        var card = new Border { Child = body, Margin = new Thickness(0, 0, last ? 0 : 12, 0) };
        card.SetResourceReference(StyleProperty, "Card");
        System.Windows.Automation.AutomationProperties.SetName(card, $"{s.Value} {s.Label}");
        return card;
    }
}
