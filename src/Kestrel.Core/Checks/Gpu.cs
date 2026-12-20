using Microsoft.Win32;

namespace Kestrel.Core.Checks;

/// <summary>Graphics card load and memory, from Windows' own GPU counters (the ones Task Manager shows). Works for
/// any vendor; null where Windows doesn't offer the counters (older drivers, remote sessions).</summary>
public static class Gpu
{
    public sealed record Reading(double Busy, long MemoryUsed, long MemoryTotal, double? Celsius = null);

    /// <summary>Busiest 3D engine share (0–1) and dedicated memory in use. Null when there is no GPU counter.</summary>
    public static Reading? Read()
    {
        lock (Gate)
        {
            if (!Open()) return null;
            if (PdhCollectQueryData(_query) != 0) return null;
            if (!_primed) // a share of time needs two samples; later calls measure since the previous one
            {
                Thread.Sleep(250);
                if (PdhCollectQueryData(_query) != 0) return null;
                _primed = true;
            }
            var engines = Values(_engine);
            if (engines is null || engines.Count == 0) return null;
            // Per process and engine; Task Manager's "3D" figure is the sum over processes for each adapter.
            var byAdapter = new Dictionary<string, double>();
            foreach (var (name, value) in engines)
            {
                var i = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                var adapter = i >= 0 ? name[i..Math.Min(name.Length, i + 27)] : "";
                byAdapter[adapter] = byAdapter.GetValueOrDefault(adapter) + value;
            }
            long used = (long)(Values(_memory)?.Select(v => v.value).DefaultIfEmpty(0).Max() ?? 0);
            return new(Math.Clamp(byAdapter.Values.Max() / 100, 0, 1), used, TotalMemory(), Temperature());
        }
    }

    // Windows' performance-counter library, with one query kept open. Asking through WMI gave the same figures but made
    // Windows compute every counter of every process each time (hundreds of milliseconds, every five seconds).
    static readonly object Gate = new();
    static IntPtr _query, _engine, _memory;
    static bool _tried, _primed;

    static bool Open()
    {
        if (_tried) return _engine != IntPtr.Zero;
        _tried = true;
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0) return false;
        if (PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _engine) != 0) { _engine = IntPtr.Zero; return false; }
        if (PdhAddEnglishCounter(_query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out _memory) != 0) _memory = IntPtr.Zero;
        return true;
    }

    static List<(string name, double value)>? Values(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return null;
        const uint asDouble = 0x200 | 0x8000; // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100
        const int moreData = unchecked((int)0x800007D2);
        int size = 0;
        if (PdhGetFormattedCounterArray(counter, asDouble, ref size, out _, IntPtr.Zero) != moreData || size <= 0) return null;
        var buf = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, asDouble, ref size, out int n, buf) != 0) return null;
            var list = new List<(string, double)>(n);
            int step = System.Runtime.InteropServices.Marshal.SizeOf<CounterItem>();
            for (int i = 0; i < n; i++)
            {
                var it = System.Runtime.InteropServices.Marshal.PtrToStructure<CounterItem>(buf + i * step);
                if (it.Status is 0 or 1) list.Add((System.Runtime.InteropServices.Marshal.PtrToStringUni(it.Name) ?? "", it.Value)); // valid or new data
            }
            return list;
        }
        finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(buf); }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct CounterItem { public IntPtr Name; public uint Status; public double Value; }

    [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "PdhOpenQueryW")] static extern int PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [System.Runtime.InteropServices.DllImport("pdh.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "PdhAddEnglishCounterW")] static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [System.Runtime.InteropServices.DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
    [System.Runtime.InteropServices.DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")] static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref int size, out int count, IntPtr items);

    /// <summary>The hottest GPU's temperature as the display driver reports it to Windows: the same source Task Manager
    /// uses (WDDM 2.4+). No extra driver, any vendor. Null when the driver doesn't report one.</summary>
    public static double? Temperature()
    {
        try
        {
            var en = new EnumAdapters2 { NumAdapters = 0, Adapters = IntPtr.Zero };
            if (D3DKMTEnumAdapters2(ref en) != 0 || en.NumAdapters == 0) return null;
            int size = System.Runtime.InteropServices.Marshal.SizeOf<AdapterInfo>();
            en.Adapters = System.Runtime.InteropServices.Marshal.AllocHGlobal(size * (int)en.NumAdapters);
            try
            {
                if (D3DKMTEnumAdapters2(ref en) != 0) return null;
                double? best = null;
                for (int i = 0; i < en.NumAdapters; i++)
                {
                    var a = System.Runtime.InteropServices.Marshal.PtrToStructure<AdapterInfo>(en.Adapters + i * size);
                    var perf = new AdapterPerfData();
                    var h = System.Runtime.InteropServices.GCHandle.Alloc(perf, System.Runtime.InteropServices.GCHandleType.Pinned);
                    try
                    {
                        var q = new QueryAdapterInfo { hAdapter = a.hAdapter, Type = 62 /* KMTQAITYPE_ADAPTERPERFDATA */, pPrivateDriverData = h.AddrOfPinnedObject(), PrivateDriverDataSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<AdapterPerfData>() };
                        if (D3DKMTQueryAdapterInfo(ref q) == 0)
                        {
                            perf = (AdapterPerfData)h.Target!;
                            double c = perf.Temperature / 10.0; // deci-degrees Celsius
                            if (c is > 5 and < 125) best = Math.Max(best ?? 0, c);
                        }
                    }
                    finally { h.Free(); var close = new CloseAdapter { hAdapter = a.hAdapter }; D3DKMTCloseAdapter(ref close); }
                }
                return best;
            }
            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(en.Adapters); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct EnumAdapters2 { public uint NumAdapters; public IntPtr Adapters; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct AdapterInfo { public uint hAdapter; public uint LuidLow; public int LuidHigh; public uint NumOfSources; public int bPrecisePresentRegionsPreferred; } // LUID is two 4-byte fields: no 8-byte alignment

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct QueryAdapterInfo { public uint hAdapter; public int Type; public IntPtr pPrivateDriverData; public uint PrivateDriverDataSize; }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct AdapterPerfData
    {
        public uint PhysicalAdapterIndex;
        public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOC, MemoryBandwidth, PCIEBandwidth;
        public uint FanRPM, Power, Temperature; // ULONG each, Temperature in tenths of a degree
        public byte PowerStateOverride;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct CloseAdapter { public uint hAdapter; }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int D3DKMTEnumAdapters2(ref EnumAdapters2 e);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QueryAdapterInfo q);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CloseAdapter c);

    static long _total = -1;

    /// <summary>The largest card's own memory, from the driver's registry entry (WMI's AdapterRAM stops at 4 GB).</summary>
    static long TotalMemory()
    {
        if (_total >= 0) return _total;
        long best = 0;
        try
        {
            using var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var sub in cls?.GetSubKeyNames() ?? [])
            {
                using var k = cls!.OpenSubKey(sub);
                if (k?.GetValue("HardwareInformation.qwMemorySize") is long q) best = Math.Max(best, q);
                else if (k?.GetValue("HardwareInformation.qwMemorySize") is byte[] b && b.Length >= 8) best = Math.Max(best, BitConverter.ToInt64(b, 0));
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return _total = best;
    }
}
