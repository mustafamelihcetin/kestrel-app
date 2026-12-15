using Kestrel.Core;
using Kestrel.Core.Startup;

namespace Kestrel.Pages;

public static class Labels
{
    public static string Source(SourceKind s) => s switch
    {
        SourceKind.RunKey => Loc.T("Startup app", "Başlangıç uygulaması"),
        SourceKind.StartupFolder => Loc.T("Startup folder", "Başlangıç klasörü"),
        SourceKind.ScheduledTask => Loc.T("Scheduled task", "Zamanlanmış görev"),
        SourceKind.Service => Loc.T("Service", "Hizmet"),
        SourceKind.Driver => Loc.T("Driver", "Sürücü"),
        SourceKind.Winlogon => "Winlogon",
        SourceKind.ImageHijack => Loc.T("Image hijack", "Program yönlendirme"),
        SourceKind.AppInit => "AppInit",
        SourceKind.OfficeAddin => Loc.T("Office add-in", "Office eklentisi"),
        SourceKind.Wmi => Loc.T("WMI event", "WMI olayı"),
        SourceKind.ActiveSetup => "Active Setup",
        SourceKind.Expert => Loc.T("Deep system hook", "Derin sistem kancası"),
        SourceKind.PolicyRun => Loc.T("Startup app (policy)", "Başlangıç uygulaması (ilke)"),
        _ => s.ToString(),
    };

    public static string SourceGlyph(SourceKind s) => s switch
    {
        SourceKind.RunKey => "\uE7B5",
        SourceKind.StartupFolder => "\uE8B7",
        SourceKind.ScheduledTask => "\uE823",
        SourceKind.Service => "\uE912",
        SourceKind.Driver => "\uE964",
        SourceKind.OfficeAddin => "\uE8A5",
        _ => "\uE83D",
    };

    public static string Trust(TrustClass t) => t switch
    {
        TrustClass.Windows => Loc.T("Part of Windows", "Windows'un parçası"),
        TrustClass.Microsoft => Loc.T("Microsoft", "Microsoft"),
        TrustClass.Signed => Loc.T("Signed by its publisher", "Yayıncısı tarafından imzalı"),
        TrustClass.Unsigned => Loc.T("Not signed", "İmzasız"),
        TrustClass.Missing => Loc.T("File not found", "Dosya bulunamadı"),
        _ => t.ToString(),
    };

    public static (string title, string glyph, string brush) Advice(Advice a, TrustClass t) => a switch
    {
        Core.Startup.Advice.SafeToDisable when t == TrustClass.Missing =>
            (Loc.T("Leftover — its program is gone", "Programı silinmiş, kaydı kalmış"), "\uE74D", "Caution"),
        Core.Startup.Advice.SafeToDisable => (Loc.T("Safe to turn off at startup", "Başlangıçta kapatılabilir"), "\uE73E", "Success"),
        Core.Startup.Advice.Optional => (Loc.T("Optional — depends on how you use it", "İsteğe bağlı — kullanımına göre"), "\uE946", "Info"),
        Core.Startup.Advice.Keep => (Loc.T("Better left on", "Açık kalması iyi olur"), "\uE72E", "Caution"),
        _ => (Loc.T("Kestrel doesn't know this one", "Kestrel bunu tanımıyor"), "\uE9CE", "Info"),
    };
}
