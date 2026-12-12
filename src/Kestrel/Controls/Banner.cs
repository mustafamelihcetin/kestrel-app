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
    readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, FontSize = 14 };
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
        Grid.SetColumn(_text, 1); Grid.SetColumn(_action, 2); Grid.SetColumn(_close, 3);
        g.Children.Add(_icon); g.Children.Add(_text); g.Children.Add(_action); g.Children.Add(_close);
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
        SetResourceReference(BorderBrushProperty, key);
        SetResourceReference(BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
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
