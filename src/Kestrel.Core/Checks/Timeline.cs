using System.Diagnostics.Eventing.Reader;

namespace Kestrel.Core.Checks;

public enum MomentKind { Shutdown, BlueScreen, AppCrash, AppHang, DiskError, HardwareError, Update, Device }

/// <summary>One thing that happened, in plain words.</summary>
public sealed record Moment(DateTime Time, MomentKind Kind, string Text, string? Detail = null)
{
    public bool Serious => Kind is MomentKind.Shutdown or MomentKind.BlueScreen or MomentKind.DiskError or MomentKind.HardwareError;
}

/// <summary>Crashes, freezes, hardware and disk errors, updates and device drop-offs on one time line, from Windows' own
/// logs. Seeing them side by side is what explains most "it just restarted" stories.</summary>
public static class Timeline
{
    public static List<Moment> Read(int days = 30)
    {
        var since = DateTime.Now.AddDays(-days);
        var list = new List<Moment>();
        foreach (var e in Query("System", "Microsoft-Windows-Kernel-Power", "41", since))
            list.Add(new(e.Time, MomentKind.Shutdown, Loc.T("Shut down unexpectedly", "Beklenmedik kapanma"),
                Loc.T("A crash, a freeze, a power cut or the power button held down.", "Çökme, donma, elektrik kesintisi ya da güç tuşuna uzun basma.")));
        foreach (var e in Query("System", "Microsoft-Windows-WER-SystemErrorReporting", "1001", since))
            list.Add(new(e.Time, MomentKind.BlueScreen, Loc.T("Blue screen", "Mavi ekran"),
                Loc.T("Windows stopped to protect itself; usually a driver or hardware fault.", "Windows kendini korumak için durdu; genelde bir sürücü ya da donanım sorunu.")));
        foreach (var e in Query("Application", "Application Error", "1000", since))
            list.Add(new(e.Time, MomentKind.AppCrash, Loc.T($"{App(e.First)} crashed", $"{App(e.First)} çöktü")));
        foreach (var e in Query("Application", "Application Hang", "1002", since))
            list.Add(new(e.Time, MomentKind.AppHang, Loc.T($"{App(e.First)} stopped responding", $"{App(e.First)} yanıt vermedi")));
        // Disk errors: one line per disk per day, with the disk's name (they come in bursts of dozens).
        var models = DiskModels();
        foreach (var g in Query("System", "disk", "7,51,153", since).GroupBy(e => (e.Time.Date, Disk: DiskNumber(e.First))))
        {
            var name = g.Key.Disk is int n && models.TryGetValue(n, out var m) ? m : Loc.T("a disk", "bir disk");
            bool usb = name.Contains("USB", StringComparison.OrdinalIgnoreCase);
            list.Add(new(g.Max(e => e.Time), MomentKind.DiskError,
                g.Count() == 1 ? Loc.T($"Disk error on {name}", $"{name}: disk hatası") : Loc.T($"{g.Count()} disk errors on {name}", $"{name}: {g.Count()} disk hatası"),
                usb ? Loc.T("An external disk that sleeps, loses power or comes loose shows up like this. Try another cable or port, or a powered hub.",
                            "Uykuya geçen, gücü yetmeyen ya da bağlantısı gevşeyen harici diskler böyle görünür. Başka bir kablo ya da giriş, veya güç beslemeli bir hub dene.")
                    : Loc.T("Windows couldn't read or write part of the disk. If it repeats, back up and check its health.",
                            "Windows diskin bir bölümünü okuyamadı ya da yazamadı. Tekrarlıyorsa yedek al ve disk sağlığına bak.")));
        }
        foreach (var e in Query("System", "Ntfs", "55", since))
            list.Add(new(e.Time, MomentKind.DiskError, Loc.T("File system damage found", "Dosya sisteminde bozukluk bulundu"),
                Loc.T("Windows found damage on a drive; it repairs it at the next restart or with a disk check.", "Windows bir sürücüde bozukluk buldu; sonraki açılışta ya da disk denetimiyle onarır.")));
        foreach (var e in Query("System", "Microsoft-Windows-WHEA-Logger", "17,18,19,47", since))
            list.Add(new(e.Time, MomentKind.HardwareError, Loc.T("Hardware error reported", "Donanım hatası bildirildi"),
                Loc.T("The processor, memory or a PCIe device reported an error.", "İşlemci, bellek ya da bir PCIe aygıtı hata bildirdi.")));
        // Updates, without Defender's several-a-day definition refreshes; several on one day become one line.
        foreach (var g in Query("System", "Microsoft-Windows-WindowsUpdateClient", "19", since)
                     .Where(e => !(e.First ?? "").Contains("KB2267602") && !(e.First ?? "").Contains("Security Intelligence", StringComparison.OrdinalIgnoreCase))
                     .GroupBy(e => e.Time.Date))
            list.Add(new(g.Max(e => e.Time), MomentKind.Update, g.Count() == 1 ? Loc.T($"Update installed: {Short(g.First().First)}", $"Güncelleme kuruldu: {Short(g.First().First)}")
                                                                               : Loc.T($"{g.Count()} updates installed", $"{g.Count()} güncelleme kuruldu"),
                g.Count() > 1 ? string.Join("\n", g.Take(4).Select(e => Short(e.First))) + (g.Count() > 4 ? Loc.T($"\n+{g.Count() - 4} more", $"\n+{g.Count() - 4} tane daha") : "") : null));
        // Devices: failures one by one, a flapping device once per day with its count (dozens of lines would drown the rest).
        foreach (var d in Devices.Read(days).Where(d => !d.Virtual))
        {
            foreach (var f in d.Events.Where(x => x.Change == DeviceChange.Failed))
                list.Add(new(f.Time, MomentKind.Device, Loc.T($"{d.Name} was removed as faulty", $"{d.Name} arızalı diye çıkarıldı")));
            if (d.Flapping)
                foreach (var day in d.Events.Where(x => x.Change == DeviceChange.Removed).GroupBy(x => x.Time.Date))
                    list.Add(new(day.Max(x => x.Time), MomentKind.Device, day.Count() == 1 ? Loc.T($"{d.Name} dropped off", $"{d.Name} koptu")
                                                                                          : Loc.T($"{d.Name} dropped off {day.Count()}×", $"{d.Name} {day.Count()} kez koptu")));
        }
        return list.OrderByDescending(m => m.Time).Take(400).ToList();
    }

    /// <summary>"chrome.exe" → "Chrome"; the name people know rather than the file.</summary>
    static string App(string? exe)
    {
        if (string.IsNullOrWhiteSpace(exe)) return Loc.T("A program", "Bir program");
        var n = Path.GetFileNameWithoutExtension(exe.Trim());
        return n.Length > 1 ? char.ToUpperInvariant(n[0]) + n[1..] : n;
    }

    static int? DiskNumber(string? device) =>
        device is not null && System.Text.RegularExpressions.Regex.Match(device, @"Harddisk(\d+)") is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    /// <summary>Disk number → model ("WD Elements 107C USB Device"), for naming disk errors.</summary>
    static Dictionary<int, string> DiskModels()
    {
        var d = new Dictionary<int, string>();
        try
        {
            using var s = new System.Management.ManagementObjectSearcher("SELECT Index, Model FROM Win32_DiskDrive");
            foreach (System.Management.ManagementObject o in s.Get())
                if (o["Index"] is uint i && o["Model"] is string m) d[(int)i] = m.Trim().Replace(" USB Device", " (USB)");
        }
        catch (Exception ex) when (ex is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { }
        return d;
    }

    /// <summary>"9NBLGGH4NNS1-Microsoft.WindowsCalculator" → "Microsoft.WindowsCalculator"; long titles cut.</summary>
    internal static string Short(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        s = System.Text.RegularExpressions.Regex.Replace(s, @"^9[0-9A-Z]{11}-", "");
        return s.Length > 70 ? s[..70] + "…" : s;
    }

    sealed record Raw(DateTime Time, string? First);

    static IEnumerable<Raw> Query(string log, string provider, string ids, DateTime since)
    {
        var ms = (long)(DateTime.Now - since).TotalMilliseconds;
        var q = new EventLogQuery(log, PathType.LogName,
            $"*[System[Provider[@Name='{provider}'] and ({string.Join(" or ", ids.Split(',').Select(i => $"EventID={i}"))}) and TimeCreated[timediff(@SystemTime) <= {ms}]]]")
            { ReverseDirection = true };
        var list = new List<Raw>();
        try
        {
            using var r = new EventLogReader(q);
            for (var e = r.ReadEvent(); e is not null && list.Count < 300; e = r.ReadEvent())
                using (e)
                    if (e.TimeCreated is { } t) list.Add(new(t, e.Properties.Count > 0 ? e.Properties[0].Value?.ToString() : null));
        }
        catch (Exception ex) when (ex is EventLogNotFoundException or UnauthorizedAccessException or EventLogException) { }
        return list;
    }
}
