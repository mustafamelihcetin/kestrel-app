using System.Windows.Controls;
using Kestrel.Core;

namespace Kestrel.Pages;

/// <summary>The sections of the app, in rail order. Glyphs are Segoe Fluent Icons.</summary>
public static class Registry
{
    public static List<NavEntry> All() =>
    [
        new("overview", "\uE80F", Loc.T("Overview", "Genel bakış"), () => new Placeholder("Overview")),
    ];
}
