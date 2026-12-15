using System.Diagnostics;
using System.Runtime.InteropServices;
using Kestrel.Core;

namespace Kestrel.Controls;

/// <summary>Explorer refresh, least disruptive first: a silent "settings changed" broadcast; when a change needs a real
/// restart, Kestrel does it itself and reopens the folder windows that were open, unless a copy or move is running,
/// in which case it waits for the person.</summary>
public static class Shell
{
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int eventId, uint flags, IntPtr a, IntPtr b);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, UIntPtr wParam, string? lParam, uint flags, uint timeout, out UIntPtr result);

    /// <summary>Tells Explorer and every window that settings, policies and file associations changed. Invisible.</summary>
    public static void Refresh() => Task.Run(() =>
    {
        try
        {
            SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0x1000 /* SHCNF_FLUSH */, IntPtr.Zero, IntPtr.Zero);
            foreach (var area in new string?[] { null, "Policy", "ImmersiveColorSet", "TraySettings", "Environment" })
                SendMessageTimeout((IntPtr)0xFFFF, 0x001A /* WM_SETTINGCHANGE */, UIntPtr.Zero, area, 0x0002 /* SMTO_ABORTIFHUNG */, 1000, out _);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    });

    /// <summary>True while Explorer is copying, moving or deleting files: a restart now would cut that short.</summary>
    public static bool Busy => FindWindow("OperationStatusWindow", null) != IntPtr.Zero;

    /// <summary>Restarts Explorer when it is safe, reopening open folder windows. Returns false (and does nothing)
    /// when a file operation is running; the caller then offers the button.</summary>
    public static bool SmartRestart()
    {
        Refresh();
        if (Busy) return false;
        Restart();
        return true;
    }

    static System.Windows.Threading.DispatcherTimer? _soon;

    /// <summary>Several switches in a row restart Explorer once: 3 s after the last one. When a copy is running,
    /// <paramref name="onBusy"/> runs instead (show the button).</summary>
    public static void SmartRestartSoon(Action onBusy)
    {
        Refresh();
        _soon?.Stop();
        _soon = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _soon.Tick += (_, _) => { _soon!.Stop(); if (!SmartRestart()) onBusy(); };
        _soon.Start();
    }

    /// <summary>Restarts Explorer and reopens the folder windows that were open.</summary>
    public static void Restart()
    {
        var folders = OpenFolders();
        foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
        _ = Task.Run(async () =>
        {
            // Windows restarts the shell by itself; start it in case it doesn't, then bring the folders back.
            await Task.Delay(1500);
            if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe");
            await Task.Delay(2000);
            foreach (var f in folders.Take(12))
                try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{f}\"") { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { }
        });
    }

    static List<string> OpenFolders()
    {
        var list = new List<string>();
        try
        {
            var t = Type.GetTypeFromProgID("Shell.Application");
            if (t is null) return list;
            dynamic shell = Activator.CreateInstance(t)!;
            foreach (dynamic w in shell.Windows())
            {
                try
                {
                    string? path = w.Document?.Folder?.Self?.Path;
                    string? name = w.FullName;
                    if (path is { Length: > 0 } && name is not null && name.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) && !list.Contains(path)) list.Add(path);
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return list;
    }

    public static string ButtonLabel => Loc.T("Refresh Explorer", "Explorer'ı yenile");
    public static string ButtonTip => Loc.T("A file copy is running, so Kestrel didn't restart Explorer. Restart it when the copy is done: open folders come back. Or leave it: it applies at next sign-in.",
                                            "Bir dosya kopyalaması sürdüğü için Kestrel Explorer'ı yeniden başlatmadı. Kopyalama bitince yenile: açık klasörlerin geri açılır. Beklersen bir sonraki oturum açışta kendiliğinden geçerli olur.");
}
