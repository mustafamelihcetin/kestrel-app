using System.Windows;
using System.Windows.Controls;

namespace Kestrel.Controls;

/// <summary>A toggle that never flips itself. Mouse, keyboard and screen readers (UI Automation
/// Toggle) all end up in <see cref="OnToggle"/>; instead of changing state it asks the page to do
/// the real work, and the page updates <c>IsChecked</c> from the result. So the switch can never
/// show "on" for a change that didn't happen.</summary>
public sealed class Switch : CheckBox
{
    public static readonly RoutedEvent ToggleRequestedEvent = EventManager.RegisterRoutedEvent(
        nameof(ToggleRequested), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Switch));

    public event RoutedEventHandler ToggleRequested
    {
        add => AddHandler(ToggleRequestedEvent, value);
        remove => RemoveHandler(ToggleRequestedEvent, value);
    }

    public Switch() => SetResourceReference(StyleProperty, "ToggleSwitch");

    protected override void OnToggle() => RaiseEvent(new RoutedEventArgs(ToggleRequestedEvent, this));
}
