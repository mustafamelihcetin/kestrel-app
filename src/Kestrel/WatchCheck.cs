using System.Diagnostics;
using System.Windows;
using Kestrel.Core;
using Kestrel.Core.Care;
using Kestrel.Core.History;
using Kestrel.Core.Startup;

namespace Kestrel;

/// <summary>Headless runs started by Kestrel's own scheduled tasks.</summary>
public static class WatchCheck
{
    /// <summary>--check: scan, and if something new starts with Windows, say so in a notification.</summary>
    public static void Run()
    {
        var all = Scanner.ScanAll();
        var fresh = Watch.Record(all);
        if (fresh.Count == 0) { Application.Current.Shutdown(); return; }

        var icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Visible = true,
            Text = Kestrel.Core.AppId.Name,
            BalloonTipTitle = Loc.T("New at startup", "Başlangıçta yeni"),
            BalloonTipText = fresh.Count == 1
                ? Loc.T($"{fresh[0].Name} now starts with Windows.", $"{fresh[0].Name} artık Windows ile başlıyor.")
                : Loc.T($"{fresh.Count} new items now start with Windows: {string.Join(", ", fresh.Take(3).Select(f => f.Name))}",
                        $"{fresh.Count} yeni öğe artık Windows ile başlıyor: {string.Join(", ", fresh.Take(3).Select(f => f.Name))}"),
        };
        void Open()
        {
            Process.Start(new ProcessStartInfo(AppData.LaunchPath, "--page startup") { UseShellExecute = true });
            Quit();
        }
        void Quit() { icon.Visible = false; icon.Dispose(); Application.Current.Shutdown(); }
        icon.BalloonTipClicked += (_, _) => Open();
        icon.Click += (_, _) => Open();
        icon.ShowBalloonTip(15000);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        timer.Tick += (_, _) => { timer.Stop(); Quit(); };
        timer.Start();
    }

    /// <summary>--maintain: the weekly clean-up.</summary>
    public static void Maintain() => Maintenance.Run(Journal.Shared, Loc.T("Weekly care", "Haftalık bakım"));
}
