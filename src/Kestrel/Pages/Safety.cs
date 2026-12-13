using Kestrel.Controls;
using Kestrel.Core;
using Kestrel.Core.Care;

namespace Kestrel.Pages;

/// <summary>Takes the daily restore point before a change, telling the user while it happens (it can take up to a minute).</summary>
static class Safety
{
    public static async Task Before(Banner banner, string what)
    {
        if (!RestorePoint.Due) return;
        banner.Show(BannerKind.Info, Loc.T("First, a Windows restore point as a safety net. This can take up to a minute, once a day.",
                                           "Önce güvenlik için bir Windows geri yükleme noktası alınıyor. Günde bir kez, bir dakika kadar sürebilir."));
        await RestorePoint.EnsureAsync(what);
        banner.Hide();
    }

    /// <summary>Windows said no. Not admin: offer the restart. Already admin: restarting won't help, so say what refused.</summary>
    public static void Refused(Banner banner, string needsAdmin, Exception? ex = null, string where = "")
    {
        if (ex is not null) ErrorLog.Write(ex, where);
        if (!Elevation.IsAdmin)
            banner.Show(BannerKind.Caution, needsAdmin, Loc.T("Restart as admin", "Yönetici olarak aç"), () => MainWindow.Current?.RestartAsAdmin());
        else
            banner.Show(BannerKind.Critical, Loc.T("Windows refused this even for an admin — usually security software or a protected setting.",
                                                   "Windows yönetici olsan bile bunu reddetti; genellikle bir güvenlik yazılımı ya da korunan bir ayar yüzünden.")
                                             + (ex is null ? "" : " (" + ex.Message + ")"));
    }

    /// <summary>For the few changes that are risky or can't be undone: say what happens and ask, with "No" as the default.</summary>
    public static bool Confirm(System.Windows.DependencyObject owner, string what)
    {
        var w = System.Windows.Window.GetWindow(owner);
        var r = w is null
            ? System.Windows.MessageBox.Show(what, "Kestrel", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No)
            : System.Windows.MessageBox.Show(w, what, "Kestrel", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning, System.Windows.MessageBoxResult.No);
        return r == System.Windows.MessageBoxResult.Yes;
    }
}
