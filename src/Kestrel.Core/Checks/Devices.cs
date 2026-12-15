using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Kestrel.Core.Checks;

/// <summary>One plug or unplug, as Windows' Plug and Play manager logged it.</summary>
public sealed record DeviceEvent(DateTime Time, string InstanceId, DeviceChange Change);

public enum DeviceChange { Connected, Removed, Failed, New }

/// <summary>Everything one device did in the period, with the plain-words verdict.</summary>
public sealed record DeviceSummary(string Key, string Name, string Category, bool Virtual, List<DeviceEvent> Events)
{
    public int Connects => Events.Count(e => e.Change is DeviceChange.Connected or DeviceChange.New);
    public int Removals => Events.Count(e => e.Change is DeviceChange.Removed or DeviceChange.Failed);
    public int Failures => Events.Count(e => e.Change == DeviceChange.Failed);
    public DateTime Last => Events.Max(e => e.Time);
    public int RemovalsSince(DateTime t) => Events.Count(e => e.Time >= t && e.Change is DeviceChange.Removed or DeviceChange.Failed);

    /// <summary>A physical device that drops off on its own again and again: the usual source of the connect/disconnect
    /// chime. Three times in a day, or ten in a week.</summary>
    public bool Flapping => !Virtual && (RemovalsSince(DateTime.Now.AddDays(-1)) >= 3 || Removals >= 10);
}

/// <summary>Reads what was plugged in and out from the Kernel-PnP logs (on by default; no extra logging to switch on).
/// Devices started in the minutes after a boot are not counted as plugged in: Windows starts every device then.</summary>
public static class Devices
{
    const string Config = "Microsoft-Windows-Kernel-PnP/Configuration";
    const string Manage = "Microsoft-Windows-Kernel-PnP/Device Management";

    public static List<DeviceSummary> Read(int days = 7)
    {
        var since = DateTime.Now.AddDays(-days);
        var boots = BootTimes(since);
        var downs = ShutdownTimes(since);
        var events = new List<DeviceEvent>();
        // 410: device started (a plug-in, or every device during a boot); 400: a device configured for the first time.
        foreach (var (time, id, eventId) in Query(Config, "400,410", since))
        {
            if (eventId == 410 && boots.Any(b => time >= b && time <= b.AddMinutes(3))) continue;
            events.Add(new(time, id, eventId == 400 ? DeviceChange.New : DeviceChange.Connected));
        }
        // 1010: "surprise removed": gone from the bus without being stopped first (unplugged, or dropped off);
        // 1011: removed because it reported itself failing.
        foreach (var (time, id, eventId) in Query(Manage, "1010,1011", since))
        {
            // Going to sleep or shutting down removes devices too; only what drops off while the PC runs counts.
            if (eventId == 1010 && downs.Any(d => time >= d.AddMinutes(-3) && time <= d.AddMinutes(1))) continue;
            if (eventId == 1010 && boots.Any(b => time >= b.AddMinutes(-10) && time <= b.AddMinutes(3))) continue; // a restart without a logged shutdown
            events.Add(new(time, id, eventId == 1011 ? DeviceChange.Failed : DeviceChange.Removed));
        }

        return events.GroupBy(e => GroupKey(e.InstanceId), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var id = g.First().InstanceId;
                // Software-made devices (VPN adapters, printer queues, RAS ports) are "virtual"; audio endpoints are not:
                // a Bluetooth headset coming and going is exactly what plays the chime.
                bool audio = id.StartsWith(@"SWD\MMDEVAPI", StringComparison.OrdinalIgnoreCase);
                bool isVirtual = !audio && (id.StartsWith(@"SWD\", StringComparison.OrdinalIgnoreCase) || id.StartsWith(@"ROOT\", StringComparison.OrdinalIgnoreCase));
                var (name, category) = Describe(g.Select(e => e.InstanceId).Distinct(StringComparer.OrdinalIgnoreCase));
                return new DeviceSummary(g.Key, name, category, isVirtual, g.OrderBy(e => e.Time).ToList());
            })
            // Bare plumbing (hubs, root ports, storage volumes) only matters when it fails.
            // Disk volumes and backup snapshots come and go by design: shown only when one fails.
            .Where(d => d.Failures > 0 || (d.Category is not ("Volume" or "VolumeSnapshot") && (d.Removals > 0 || !Plumbing(d.Category, d.Name))))
            .OrderByDescending(d => d.Flapping || d.Failures > 0).ThenByDescending(d => d.Removals).ThenByDescending(d => d.Last)
            .ToList();
    }

    static bool Plumbing(string category, string name) =>
        category is "USB" or "System" or "Volume" or "SoftwareDevice" or "VolumeSnapshot" or "DiskDrive" or "SCSIAdapter" or "HDC"
        || name.Equals("Volume", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Generic volume", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Hub", StringComparison.OrdinalIgnoreCase) || name.Contains("Root", StringComparison.OrdinalIgnoreCase);

    /// <summary>The parts of one USB gadget (MI_00, MI_01, its HID children) share VID and PID: one row for all.</summary>
    static string GroupKey(string id)
    {
        var m = System.Text.RegularExpressions.Regex.Match(id, @"VID_([0-9A-F]{4})&PID_([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success) return $"USB:{m.Groups[1].Value}:{m.Groups[2].Value}".ToUpperInvariant();
        // SWD\ExpressVPNWintun\{guid}, a new instance each time: one row for the kind.
        var parts = id.Split('\\');
        return parts.Length == 3 && parts[0].Equals("SWD", StringComparison.OrdinalIgnoreCase) && parts[2].StartsWith('{') ? $@"SWD\{parts[1]}" : id;
    }

    static IEnumerable<(DateTime time, string id, int eventId)> Query(string log, string ids, DateTime since)
    {
        var ms = (long)(DateTime.Now - since).TotalMilliseconds;
        var q = new EventLogQuery(log, PathType.LogName,
            $"*[System[({string.Join(" or ", ids.Split(',').Select(i => $"EventID={i}"))}) and TimeCreated[timediff(@SystemTime) <= {ms}]]]");
        var list = new List<(DateTime, string, int)>();
        try
        {
            using var r = new EventLogReader(q);
            for (var e = r.ReadEvent(); e is not null; e = r.ReadEvent())
                using (e)
                {
                    var id = e.Properties.Select(p => p.Value as string).FirstOrDefault(s => s is not null && s.Contains('\\'));
                    if (id is not null && e.TimeCreated is { } t) list.Add((t, id, e.Id));
                }
        }
        catch (Exception ex) when (ex is EventLogNotFoundException or UnauthorizedAccessException or EventLogException) { }
        return list;
    }

    /// <summary>Moments the PC shut down or went to sleep (Kernel-General 13, Kernel-Power 42).</summary>
    static List<DateTime> ShutdownTimes(DateTime since)
    {
        var list = new List<DateTime>();
        var ms = (long)(DateTime.Now - since).TotalMilliseconds;
        foreach (var (provider, id) in new[] { ("Microsoft-Windows-Kernel-General", 13), ("Microsoft-Windows-Kernel-Power", 42) })
            try
            {
                using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                    $"*[System[Provider[@Name='{provider}'] and EventID={id} and TimeCreated[timediff(@SystemTime) <= {ms}]]]"));
                for (var e = r.ReadEvent(); e is not null; e = r.ReadEvent()) using (e) if (e.TimeCreated is { } t) list.Add(t);
            }
            catch (Exception ex) when (ex is EventLogNotFoundException or UnauthorizedAccessException or EventLogException) { }
        return list;
    }

    /// <summary>Boot moments in the period (Kernel-General 12: the system started).</summary>
    static List<DateTime> BootTimes(DateTime since)
    {
        var list = new List<DateTime>();
        try
        {
            var ms = (long)(DateTime.Now - since).TotalMilliseconds + 3_600_000;
            using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                $"*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and EventID=12 and TimeCreated[timediff(@SystemTime) <= {ms}]]]"));
            for (var e = r.ReadEvent(); e is not null; e = r.ReadEvent()) using (e) if (e.TimeCreated is { } t) list.Add(t);
        }
        catch (Exception ex) when (ex is EventLogNotFoundException or UnauthorizedAccessException or EventLogException) { }
        // Resuming from sleep or hibernation restarts devices too (Power-Troubleshooter 1).
        try
        {
            var ms = (long)(DateTime.Now - since).TotalMilliseconds;
            using var r = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                $"*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1 and TimeCreated[timediff(@SystemTime) <= {ms}]]]"));
            for (var e = r.ReadEvent(); e is not null; e = r.ReadEvent()) using (e) if (e.TimeCreated is { } t) list.Add(t.AddMinutes(-1));
        }
        catch (Exception ex) when (ex is EventLogNotFoundException or UnauthorizedAccessException or EventLogException) { }
        return list;
    }

    static readonly string[] Generic =
    [
        "USB Input Device", "USB Composite Device", "HID-compliant", "USB Mass Storage Device", "Generic USB Hub", "USB Root Hub",
        "USB Giriş Aygıtı", "USB Bileşik Aygıt", "HID uyumlu", "USB Yığın Depolama Aygıtı", "Genel USB Hub", "USB Kök Hub",
        "Unknown USB Device", "Bilinmeyen USB Aygıtı",
    ];

    /// <summary>The most telling name among the device's parts: the product string it reports over USB when Windows
    /// still knows the device, else the best of the driver names; generic ones ("USB Input Device") only as a last resort.</summary>
    static (string name, string category) Describe(IEnumerable<string> ids)
    {
        string? best = null, fallback = null, category = "";
        foreach (var id in ids)
        {
            var (desc, cls) = FromRegistry(id);
            if (cls.Length == 0) cls = Prop(id, ClassKey) ?? "";
            if (desc.Length == 0) desc = Prop(id, NameKey) ?? "";
            if (category.Length == 0 && cls.Length > 0) category = cls;
            var bus = BusReportedName(id);
            foreach (var n in new[] { bus, desc })
            {
                if (string.IsNullOrWhiteSpace(n)) continue;
                if (Generic.Any(g => n.StartsWith(g, StringComparison.OrdinalIgnoreCase))) fallback ??= n;
                else best ??= n;
            }
        }
        if (best is null && ids.FirstOrDefault() is { } first
            && System.Text.RegularExpressions.Regex.Match(first, @"VID_([0-9A-F]{4})", System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } v)
            best = fallback is null ? Loc.T($"USB device (maker {v.Groups[1].Value})", $"USB aygıtı (üretici {v.Groups[1].Value})") : $"{fallback} ({v.Groups[1].Value})";
        return (best ?? fallback ?? ids.First(), category);
    }

    static (string desc, string cls) FromRegistry(string id)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id);
            if (k is null) return ("", "");
            var name = (k.GetValue("FriendlyName") as string) ?? (k.GetValue("DeviceDesc") as string) ?? "";
            var semi = name.LastIndexOf(';'); // "@usb.inf,%usb.device%;USB Composite Device"
            if (name.StartsWith('@') && semi >= 0) name = name[(semi + 1)..];
            return (name.Trim(), (k.GetValue("Class") as string) ?? "");
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return ("", ""); }
    }

    // DEVPKEY_Device_BusReportedDeviceDesc {540b947e-8b40-45bc-a8a2-6a0b894cbda2}, 4: the product name the device itself reports.
    static readonly Guid BusDescFmt = new("540b947e-8b40-45bc-a8a2-6a0b894cbda2");

    static readonly DevPropKey ClassKey = new() { fmtid = new("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 9 };  // DEVPKEY_Device_Class
    static readonly DevPropKey NameKey = new() { fmtid = new("b725f130-47ef-101a-a5f1-02608c9ebac0"), pid = 10 }; // DEVPKEY_NAME

    static string? BusReportedName(string id) => Prop(id, new DevPropKey { fmtid = BusDescFmt, pid = 4 });

    /// <summary>A string property of a device Windows knows (present or remembered), or null.</summary>
    static string? Prop(string id, DevPropKey key)
    {
        try
        {
            if (CM_Locate_DevNodeW(out var node, id, 1 /* CM_LOCATE_DEVNODE_PHANTOM: unplugged ones too */) != 0) return null;
            uint size = 0;
            CM_Get_DevNode_PropertyW(node, ref key, out _, IntPtr.Zero, ref size, 0);
            if (size == 0) return null;
            var buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (CM_Get_DevNode_PropertyW(node, ref key, out _, buf, ref size, 0) != 0) return null;
                return Marshal.PtrToStringUni(buf)?.Trim();
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return null; }
    }

    [StructLayout(LayoutKind.Sequential)] struct DevPropKey { public Guid fmtid; public uint pid; }
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_DevNode_PropertyW(uint node, ref DevPropKey key, out uint type, IntPtr buffer, ref uint size, uint flags);
}
