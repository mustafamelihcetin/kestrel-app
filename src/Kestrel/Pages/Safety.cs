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
}
