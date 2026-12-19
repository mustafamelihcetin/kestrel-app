using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kestrel.Controls;

public enum BannerKind { Info, Success, Caution, Critical }

/// <summary>Fluent-style info bar: icon, message, optional action, close. Announced to screen
/// readers as a live region. Never times out (WCAG 2.2.1).</summary>
public sealed class Banner : Border
{
    readonly TextBlock _icon = new() { FontSize = 16, Margin = new(0, 2, 12, 0), VerticalAlignment = VerticalAlignment.Top };
    // Icon and text share one block centred on the buttons: the icon sits on the first line, so a one-line note is
    // level with its buttons and a wrapped one keeps the icon at its top.
    readonly Grid _lead = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Top, FontSize = 14, LineHeight = 20 };
    readonly Button _action = new() { Margin = new(12, 0, 0, 0), Visibility = Visibility.Collapsed };
    readonly Button _close = new() { Content = "\uE711", Margin = new(8, 0, 0, 0), Padding = new(8, 4, 8, 4), Background = Brushes.Transparent, BorderThickness = new(0) };
    Action? _onAction;

    public Banner()
    {
        _icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        _close.SetResourceReference(Control.FontFamilyProperty, "IconFont");
        AutomationProperties.SetName(_close, Kestrel.Core.Loc.T("Close", "Kapat"));
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        CornerRadius = new(8);
        Padding = new(16, 10, 8, 10);
        BorderThickness = new(1);
        Margin = new(0, 0, 0, 12);
        Visibility = Visibility.Collapsed;
        var g = new Grid();
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _lead.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _lead.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
        Grid.SetColumn(_text, 1);
        _lead.Children.Add(_icon); _lead.Children.Add(_text);
        Grid.SetColumn(_lead, 0); Grid.SetColumnSpan(_lead, 2); Grid.SetColumn(_action, 2); Grid.SetColumn(_close, 3);
        _action.VerticalAlignment = VerticalAlignment.Center; _close.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(_lead); g.Children.Add(_action); g.Children.Add(_close);
        Child = g;
        _action.Click += (_, _) => { var a = _onAction; Hide(); a?.Invoke(); };
        _close.Click += (_, _) => Hide();
    }

    public void Show(BannerKind kind, string message, string? actionLabel = null, Action? action = null)
    {
        var (glyph, key) = kind switch
        {
            BannerKind.Success => ("\uE73E", "Success"),
            BannerKind.Caution => ("\uE7BA", "Caution"),
            BannerKind.Critical => ("\uEA39", "Critical"),
            _ => ("\uE946", "Info"),
        };
        _icon.Text = glyph;
        _icon.SetResourceReference(TextBlock.ForegroundProperty, key);
        // A tinted note (Fluent InfoBar): a soft wash of the kind's colour and a faint edge, not a bright outline.
        var tone = (Application.Current.TryFindResource(key) as SolidColorBrush)?.Color ?? Colors.Gray;
        Background = new SolidColorBrush(Color.FromArgb(0x1F, tone.R, tone.G, tone.B));
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, tone.R, tone.G, tone.B));
        _text.Text = message;
        _onAction = action;
        _action.Content = actionLabel;
        _action.Visibility = actionLabel is null ? Visibility.Collapsed : Visibility.Visible;
        Visibility = Visibility.Visible;
        (UIElementAutomationPeer.FromElement(_text) ?? UIElementAutomationPeer.CreatePeerForElement(_text))
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    public void Hide() => Visibility = Visibility.Collapsed;
}
