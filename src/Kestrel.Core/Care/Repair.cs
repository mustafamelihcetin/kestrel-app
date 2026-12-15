using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Kestrel.Core.Care;

/// <summary>Where a running repair is: a share done (null while it can't tell) and the line Windows printed last.</summary>
public sealed record RepairProgress(double? Done, string Line);

/// <summary>How a repair ended. <see cref="Message"/> is Windows' own closing sentence, in the language of Windows.</summary>
public sealed record RepairResult(bool Ok, string Message, TimeSpan Took);

/// <summary>Windows' repair tools run inside Kestrel instead of a console window: hidden, their output read line by line
/// for the percentage and the final sentence. Each tool is one or more plain commands, never a shell string.</summary>
public static partial class Repair
{
    public sealed record Step(string Exe, string Args, bool Unicode = false);

    /// <summary>The commands behind each tool, by id.</summary>
    public static IReadOnlyList<Step> Steps(string id) => id switch
    {
        "restore" => [new("powershell.exe", "-NoProfile -NonInteractive -Command \"Checkpoint-Computer -Description 'Kestrel' -RestorePointType MODIFY_SETTINGS\"")],
        // SFC writes UTF-16 when its output is redirected.
        "sfc" => [new("sfc.exe", "/scannow", Unicode: true)],
        "dism" => [new("dism.exe", "/Online /Cleanup-Image /RestoreHealth")],
        "components" => [new("dism.exe", "/Online /Cleanup-Image /StartComponentCleanup")],
        "network" => [new("ipconfig.exe", "/flushdns"), new("netsh.exe", "winsock reset"), new("netsh.exe", "int ip reset")],
        "icons" => [new("ie4uinit.exe", "-show")],
        _ => [],
    };

    static string TimesFile => AppData.File("repair-times.txt");

    /// <summary>How long this tool took last time on this PC, or null if it never ran here.</summary>
    public static TimeSpan? LastTook(string id)
    {
        try
        {
            foreach (var line in File.ReadAllLines(TimesFile))
                if (line.Split('=') is [var k, var v] && k == id && double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var s)) return TimeSpan.FromSeconds(s);
        }
        catch (IOException) { }
        return null;
    }

    static void SaveTook(string id, TimeSpan took)
    {
        try
        {
            var lines = File.Exists(TimesFile) ? File.ReadAllLines(TimesFile).Where(l => !l.StartsWith(id + "=")).ToList() : [];
            lines.Add(FormattableString.Invariant($"{id}={took.TotalSeconds:0}"));
            File.WriteAllLines(TimesFile, lines);
        }
        catch (IOException) { }
    }

    /// <summary>Stops the update services, sets the download cache aside (kept, renamed) and starts them again.</summary>
    static RepairResult ResetWindowsUpdate(IProgress<RepairProgress> progress)
    {
        var sw = Stopwatch.StartNew();
        string[] services = ["wuauserv", "bits", "cryptsvc"];
        try
        {
            for (int i = 0; i < services.Length; i++)
            {
                progress.Report(new(0.1 + i * 0.15, Loc.T($"Stopping {services[i]}…", $"{services[i]} durduruluyor…")));
                using var sc = new System.ServiceProcess.ServiceController(services[i]);
                if (sc.Status != System.ServiceProcess.ServiceControllerStatus.Stopped) { sc.Stop(); sc.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60)); }
            }
            var dist = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "SoftwareDistribution");
            progress.Report(new(0.55, Loc.T("Setting the download cache aside…", "İndirme önbelleği kenara alınıyor…")));
            if (Directory.Exists(dist)) Directory.Move(dist, $"{dist}.kestrel-{DateTime.Now:yyyyMMddHHmm}");
            foreach (var s in services.Reverse())
            {
                progress.Report(new(0.75, Loc.T($"Starting {s}…", $"{s} başlatılıyor…")));
                using var sc = new System.ServiceProcess.ServiceController(s);
                sc.Start(); sc.WaitForStatus(System.ServiceProcess.ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
            }
            sw.Stop(); SaveTook("wu", sw.Elapsed);
            return new(true, Loc.T("Windows Update starts from a clean slate.", "Windows Update temiz bir başlangıç yaptı."), sw.Elapsed);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ServiceProcess.TimeoutException)
        {
            // Never leave the update services off.
            foreach (var s in services) try { using var sc = new System.ServiceProcess.ServiceController(s); if (sc.Status == System.ServiceProcess.ServiceControllerStatus.Stopped) sc.Start(); } catch { }
            return new(false, ex.Message, sw.Elapsed);
        }
    }

    [GeneratedRegex(@"(\d{1,3}(?:[.,]\d+)?)\s*%")]
    private static partial Regex Percent();

    /// <summary>Runs every step of a tool, reporting progress. Needs admin for all but the icon cache.</summary>
    public static async Task<RepairResult> Run(string id, IProgress<RepairProgress> progress, CancellationToken ct = default)
    {
        if (id == "wu") return await Task.Run(() => ResetWindowsUpdate(progress), ct);
        var sw = Stopwatch.StartNew();
        var steps = Steps(id);
        string last = "";
        bool ok = true;
        for (int i = 0; i < steps.Count && ok; i++)
        {
            var s = steps[i];
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var enc = s.Unicode ? Encoding.Unicode : Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var psi = new ProcessStartInfo(s.Exe, s.Args)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = enc, StandardErrorEncoding = enc,
            };
            using var p = Process.Start(psi) ?? throw new InvalidOperationException(s.Exe);
            int index = i;
            var errTask = p.StandardError.ReadToEndAsync(ct);
            // Progress lines end in \r (they overwrite themselves in a console), so read characters, not lines.
            var sb = new StringBuilder();
            var buf = new char[256];
            int n;
            while ((n = await p.StandardOutput.ReadAsync(buf, ct)) > 0)
            {
                for (int c = 0; c < n; c++)
                {
                    char ch = buf[c];
                    if (ch is '\r' or '\n')
                    {
                        var line = sb.ToString().Replace("\0", "").Trim();
                        sb.Clear();
                        if (line.Length == 0) continue;
                        double? done = null;
                        var m = Percent().Match(line);
                        if (m.Success && double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                            done = (index + Math.Clamp(pct, 0, 100) / 100) / steps.Count;
                        else if (steps.Count > 1) done = (double)index / steps.Count;
                        if (!m.Success || line.Trim('[', ']', '=', ' ', '.').Length > 12) last = line; // a sentence, not just a bar
                        progress.Report(new(done, line));
                    }
                    else sb.Append(ch);
                }
            }
            var tail = sb.ToString().Replace("\0", "").Trim();
            if (tail.Length > 0) last = tail;
            await p.WaitForExitAsync(ct);
            var err = (await errTask).Trim();
            if (p.ExitCode != 0) { ok = false; if (err.Length > 0) last = err.Split('\n').Last().Trim(); }
        }
        sw.Stop();
        if (ok) SaveTook(id, sw.Elapsed);
        return new(ok, last, sw.Elapsed);
    }
}
