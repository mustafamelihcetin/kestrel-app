using System.Windows.Controls;
using Kestrel.Core;

namespace Kestrel.Pages;

/// <summary>The sections of the app, in rail order. Glyphs are Segoe Fluent Icons.</summary>
public static class Registry
{
    public static List<NavEntry> All() =>
    [
        new("startup", "\uE7B5", Loc.T("Startup", "Başlangıç"), () => new StartupPage()),
        new("history", "\uE81C", Loc.T("History", "Geçmiş"), () => new HistoryPage()),
    ];
}
