using System.Windows.Controls;

namespace Kestrel.Pages;

public sealed class Placeholder : UserControl
{
    public Placeholder(string title) => Content = new TextBlock { Text = title, Margin = new(32) };
}
