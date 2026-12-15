using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Kestrel.Core.Memory;

public enum MemoryPressure { Relaxed, Busy, Tight }

public sealed record MemorySnapshot(ulong Total, ulong Available, ulong CommitUsed, ulong CommitLimit)
{
    public double UsedFraction => Total == 0 ? 0 : 1 - (double)Available / Total;
    /// <summary>"Available" already counts the standby cache Windows hands out on demand, so it is the honest
    /// measure: a PC with 10% "free" but 50% available is fine. Commit near its limit means the page file is filling.</summary>
    public MemoryPressure Pressure => MemoryInfo.Judge(Total, Available, CommitUsed, CommitLimit);
}

public sealed record ProcessMemory(string Name, string Friendly, int Count, ulong Bytes, bool HasWindow, int[] Ids, string? Path = null);

/// <summary>Is this program pulling its weight? InUse: you have its window open. AtStartup: no window, and it
/// started itself with Windows, so it can be turned off there. Unneeded: an updater or crash reporter idling in
/// the background. Background: a tray tool or helper with no window; fine unless you don't recognise it.</summary>
public enum Need { InUse, Background, AtStartup, Unneeded }

/// <summary>Reads how memory is really doing, and frees the standby cache only when that helps.</summary>
public static class MemoryInfo
{
    public static MemoryPressure Judge(ulong total, ulong available, ulong commitUsed, ulong commitLimit)
    {
        if (total == 0) return MemoryPressure.Relaxed;
        double avail = (double)available / total;
        double commit = commitLimit == 0 ? 0 : (double)commitUsed / commitLimit;
        if (avail < 0.10 || commit > 0.90) return MemoryPressure.Tight;
        if (avail < 0.20 || commit > 0.80) return MemoryPressure.Busy;
        return MemoryPressure.Relaxed;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    public static MemorySnapshot Read()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m)) return new(0, 0, 0, 0);
        return new(m.ullTotalPhys, m.ullAvailPhys, m.ullTotalPageFile - m.ullAvailPageFile, m.ullTotalPageFile);
    }

    /// <summary>Programs by memory in use (private working set), grouped by name, biggest first.
    /// Windows' own processes and Kestrel itself are left out: closing them isn't the user's call.</summary>
    public static List<ProcessMemory> TopPrograms(int max = 12)
    {
        var self = Environment.ProcessId;
        int session = Process.GetCurrentProcess().SessionId;
        var rows = new List<(string name, string friendly, ulong bytes, bool win, int id, string? path)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    if (p.Id == self || p.SessionId != session || IsSystem(p.ProcessName)) continue;
                    string friendly = p.ProcessName; string? path = null;
                    try { var mm = p.MainModule; path = mm?.FileName; if (mm?.FileVersionInfo.FileDescription is { Length: > 0 } d) friendly = d; } catch { }
                    // Close to Task Manager's figure: the RAM it occupies (working set) that isn't shared with others (private).
                    ulong bytes = (ulong)Math.Min(p.WorkingSet64, p.PrivateMemorySize64);
                    rows.Add((p.ProcessName, friendly, bytes, p.MainWindowHandle != IntPtr.Zero, p.Id, path));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return rows.GroupBy(r => r.name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ProcessMemory(g.Key, g.First().friendly, g.Count(), (ulong)g.Sum(x => (decimal)x.bytes), g.Any(x => x.win), g.Select(x => x.id).ToArray(), g.Select(x => x.path).FirstOrDefault(x => x is not null)))
            .OrderByDescending(x => x.Bytes).Take(max).ToList();
    }

    static readonly HashSet<string> SystemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "dwm", "csrss", "winlogon", "svchost", "lsass", "services", "smss", "wininit", "fontdrvhost", "sihost",
        "ctfmon", "taskhostw", "RuntimeBroker", "StartMenuExperienceHost", "ShellExperienceHost", "SearchHost", "TextInputHost",
        "MsMpEng", "Memory Compression", "Registry", "System", "Idle", "audiodg", "conhost", "dllhost", "SecurityHealthSystray",
        "ApplicationFrameHost", "LockApp", "Widgets", "WidgetService", "SystemSettings", "smartscreen", "NisSrv",
    };

    public static bool IsSystem(string name) => SystemNames.Contains(name);

    // Background updaters and crash reporters: they wait for a rare event and hold memory all day.
    static readonly string[] IdleMarks = ["update", "updater", "crashpad", "crashhandler", "crashreport", "bugreport", "telemetry"];

    /// <summary>Judges one program. <paramref name="startupPaths"/> are the program files of startup entries that are on.</summary>
    public static Need Judge(ProcessMemory p, IReadOnlySet<string> startupPaths)
    {
        if (p.HasWindow) return Need.InUse;
        if (p.Path is { } path && startupPaths.Contains(path)) return Need.AtStartup;
        var n = p.Name.ToLowerInvariant();
        if (IdleMarks.Any(n.Contains)) return Need.Unneeded;
        return Need.Background;
    }

    /// <summary>Ends a windowless program (an idle updater, a tray helper the user chose to stop). It has no
    /// window to ask, and nothing unsaved to lose. Returns how many processes ended.</summary>
    public static int End(ProcessMemory p)
    {
        int ended = 0;
        foreach (var id in p.Ids)
        {
            try { using var pr = Process.GetProcessById(id); if (pr.MainWindowHandle != IntPtr.Zero) continue; pr.Kill(); pr.WaitForExit(2000); ended++; }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return ended;
    }

    /// <summary>Asks a program to close as if its window's X was clicked, so it can offer to save. Never kills.</summary>
    public static int AskToClose(ProcessMemory p)
    {
        int asked = 0;
        foreach (var id in p.Ids)
        {
            try { using var pr = Process.GetProcessById(id); if (pr.MainWindowHandle != IntPtr.Zero && pr.CloseMainWindow()) asked++; }
            catch (ArgumentException) { } // already gone
            catch (InvalidOperationException) { }
        }
        return asked;
    }

    // NtSetSystemInformation(SystemMemoryListInformation, MemoryPurgeStandbyList): what RAMMap's "Empty Standby List" does.
    [DllImport("ntdll.dll")] static extern int NtSetSystemInformation(int infoClass, ref int info, int length);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr h, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValue(string? sys, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES state, int len, IntPtr prev, IntPtr retLen);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct TOKEN_PRIVILEGES { public int Count; public long Luid; public int Attributes; }

    /// <summary>Hands the standby cache back as free memory. Needs admin. Only worth it when memory is tight:
    /// otherwise Windows just reads those files from disk again, which is slower.</summary>
    public static bool PurgeStandby()
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, 0x28 /* ADJUST_PRIVILEGES | QUERY */, out var token)) return false;
        try
        {
            if (!LookupPrivilegeValue(null, "SeProfileSingleProcessPrivilege", out var luid)) return false;
            var tp = new TOKEN_PRIVILEGES { Count = 1, Luid = luid, Attributes = 2 /* ENABLED */ };
            if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0) return false;
        }
        finally { CloseHandle(token); }
        int command = 4; // MemoryPurgeStandbyList
        return NtSetSystemInformation(80, ref command, sizeof(int)) == 0;
    }
}
