using System.Windows.Controls;
using Kestrel.Core;

namespace Kestrel.Pages;

/// <summary>The sections of the app, in rail order. Glyphs are Segoe Fluent Icons.</summary>
public static class Registry
{
    // Six places, each a plain question: how is it, what starts, what can go, what's installed, how is it running, how is it set.
    public static List<NavEntry> All() =>
    [
        new("overview", "\uE80F", Loc.T("Overview", "Genel bakış"), () => new Section(Loc.T("Overview", "Genel bakış"),
            new Section.Tab("overview", Loc.T("Overview", "Genel bakış"), () => new OverviewPage()))),
        new("startup", "\uE7B5", Loc.T("Startup", "Başlangıç"), () => new Section(Loc.T("Startup", "Başlangıç"),
            new Section.Tab("startup", Loc.T("Programs", "Programlar"), () => new StartupPage()),
            new Section.Tab("boot", Loc.T("Boot time", "Açılış süresi"), () => new BootPage()))),
        new("cleanup", "\uE74D", Loc.T("Cleanup", "Temizlik"), () => new Section(Loc.T("Cleanup", "Temizlik"),
            new Section.Tab("cleanup", Loc.T("Files", "Dosyalar"), () => new CleanupPage()),
            new Section.Tab("disk", Loc.T("Disk map", "Disk haritası"), () => new DiskPage()),
            new Section.Tab("registry", Loc.T("Registry", "Kayıt defteri"), () => new RegistryPage()))),
        new("apps", "\uE71D", Loc.T("Apps", "Uygulamalar"), () => new Section(Loc.T("Apps", "Uygulamalar"),
            new Section.Tab("apps", Loc.T("Installed", "Yüklü"), () => new AppsPage()),
            new Section.Tab("menu", Loc.T("Right-click menu", "Sağ tık menüsü"), () => new ContextMenuPage()))),
        new("memory", "\uE964", Loc.T("Performance", "Performans"), () => new Section(Loc.T("Performance", "Performans"),
            new Section.Tab("memory", Loc.T("Memory", "Bellek"), () => new MemoryPage()),
            new Section.Tab("health", Loc.T("Health", "Sağlık"), () => new HealthPage()),
            new Section.Tab("devices", Loc.T("Devices", "Cihazlar"), () => new DevicesPage()),
            new Section.Tab("events", Loc.T("Events", "Olaylar"), () => new EventsPage()))),
        new("tweaks", "\uE713", Loc.T("Settings", "Ayarlar"), () => new Section(Loc.T("Settings", "Ayarlar"),
            new Section.Tab("tweaks", Loc.T("Tweaks", "İnce ayarlar"), () => new TweaksPage()),
            new Section.Tab("care", Loc.T("Care", "Bakım"), () => new CarePage()),
            new Section.Tab("history", Loc.T("History", "Geçmiş"), () => new HistoryPage()))),
    ];

}
