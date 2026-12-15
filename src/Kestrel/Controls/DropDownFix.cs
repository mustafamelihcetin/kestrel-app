using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Kestrel.Controls;

/// <summary>The Fluent theme sizes a ComboBox's drop-down popup to its list exactly, so the list's bottom border and
/// shadow are cut off by the popup's edge. A little room under the list, given once per ComboBox, lets both show.</summary>
public static class DropDownFix
{
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(ComboBox), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            var cb = (ComboBox)s;
            if (cb.Template?.FindName("PART_Popup", cb) is Popup { Child: FrameworkElement child } p && child.Tag as string != "fixed")
            {
                p.AllowsTransparency = true; // the added room must not paint a box of its own
                p.HorizontalOffset -= 6; // the side room moves the list right; keep it under the box
                var m = child.Margin;
                child.Margin = new Thickness(m.Left + 6, m.Top, m.Right + 6, m.Bottom + 10);
                child.Tag = "fixed";
            }
        }));
}
