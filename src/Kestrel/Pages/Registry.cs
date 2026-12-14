using System.Windows.Controls;
using Kestrel.Core;

namespace Kestrel.Pages;

/// <summary>The sections of the app, in rail order. Glyphs are Segoe Fluent Icons.</summary>
public static class Registry
{
    public static List<NavEntry> All() =>
    [
        new("overview", "\uE80F", Loc.T("Overview", "Genel bakış"), () => new OverviewPage()),
        new("startup", "\uE7B5", Loc.T("Startup", "Başlangıç"), () => new StartupPage()),
        new("health", "\uE9D9", Loc.T("Health", "Sağlık"), () => new HealthPage()),
        new("boot", "\uE7E8", Loc.T("Boot", "Açılış"), () => new BootPage()),
        new("memory", "\uE964", Loc.T("Memory", "Bellek"), () => new MemoryPage()),
        new("cleanup", "\uE74D", Loc.T("Cleanup", "Temizlik"), () => new CleanupPage()),
        new("disk", "\uEDA2", Loc.T("Disk map", "Disk haritası"), () => new DiskPage()),
        new("apps", "\uE71D", Loc.T("Apps", "Uygulamalar"), () => new AppsPage()),
        new("registry", "\uE74C", Loc.T("Registry", "Kayıt defteri"), () => new RegistryPage()),
        new("menu", "\uE8FD", Loc.T("Right-click menu", "Sağ tık menüsü"), () => new ContextMenuPage()),
        new("tweaks", "\uE713", Loc.T("Tweaks", "İnce ayarlar"), () => new TweaksPage()),
        new("care", "\uE90F", Loc.T("Care", "Bakım"), () => new CarePage()),
        new("history", "\uE81C", Loc.T("History", "Geçmiş"), () => new HistoryPage()),
    ];
}
