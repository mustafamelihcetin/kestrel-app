using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kestrel.Controls;

/// <summary>Adds a placeholder to a TextBox (WPF has none) without hiding it from screen readers.</summary>
public static class SearchBox
{
    public static void Attach(TextBox box, string placeholder)
    {
        AutomationProperties.SetName(box, placeholder);
        AutomationProperties.SetHelpText(box, placeholder);
        var hint = new VisualBrush
        {
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            Visual = new TextBlock { Text = placeholder, Opacity = 0.65 },
            // A VisualBrush ignores its visual's margin; shift it so the hint starts where typed text starts.
            Transform = new TranslateTransform(11, 0),
        };
        ((TextBlock)hint.Visual).SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");
        void Update()
        {
            if (string.IsNullOrEmpty(box.Text)) box.Background = hint;
            else box.ClearValue(Control.BackgroundProperty);
        }
        box.TextChanged += (_, _) => Update();
        box.Loaded += (_, _) => Update();
    }
}
