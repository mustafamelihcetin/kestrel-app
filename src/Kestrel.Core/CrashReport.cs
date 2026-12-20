namespace Kestrel.Core;

/// <summary>Error reports. Sent to malthen.dev only with the user's yes: per error in the error box, or for all in Settings:
/// only the version, Windows build, error type and a stack with names and folders removed. Nothing else, no files, no IP kept.</summary>
public static class CrashReport
{
    public const string Repo = "https://github.com/mustafamelihcetin/kestrel-app";

    public static string Mask(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        foreach (var n in new[] { Environment.UserName, Environment.MachineName })
            if (n.Length > 2) text = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(n), "<redacted>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return text;
    }

    public const string Endpoint = "https://malthen.dev/api/crash";
    static readonly System.Text.RegularExpressions.Regex DirPart = new(@"[A-Za-z]:\\(?:[^\\\r\n:*?""<>|]+\\)*");
    static readonly System.Text.RegularExpressions.Regex WholePath = new(@"[A-Za-z]:\\[^\r\n:*?""<>|]*");
    static readonly System.Text.RegularExpressions.Regex Frame = new(@"^\s*at ([^\(]+)", System.Text.RegularExpressions.RegexOptions.Multiline);

    public sealed record Payload(string App, string Version, string Os, string Type, string Message, string Stack, string Signature, int Count);

    /// <summary>What would be sent: message with any path replaced, stack with folders cut (file names and line numbers stay).</summary>
    public static Payload Build(Exception ex, string version, int count = 1)
    {
        var inner = ex is AggregateException { InnerExceptions.Count: 1 } a ? a.InnerException! : ex;
        // Built by hand, not ex.ToString(): that repeats each message with its full paths.
        var sb = new System.Text.StringBuilder();
        for (var e = inner; e is not null; e = e.InnerException)
            sb.Append(e == inner ? "" : "---> ").Append(e.GetType().FullName).Append(": ").AppendLine(WholePath.Replace(e.Message, "<path>"))
              .AppendLine(DirPart.Replace(e.StackTrace ?? "", ""));
        var stack = Mask(sb.ToString());
        var frames = string.Join("|", Frame.Matches(inner.StackTrace ?? "").Take(6).Select(m => m.Groups[1].Value.Trim()));
        var sig = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(inner.GetType().FullName + "|" + frames)))[..16];
        return new("Kestrel", version, $"Windows {Environment.OSVersion.Version}", inner.GetType().FullName ?? "?",
                   Mask(WholePath.Replace(inner.Message, "<path>")), stack.Length > 8000 ? stack[..8000] : stack, sig, count);
    }

    static string Sent => AppData.File("crash-sent.txt");

    /// <summary>Sends in the background; the same error goes at most once a day (later repeats are counted into the next send).
    /// Never throws, never blocks the UI, gives up quietly without a network.</summary>
    public static Task Send(Exception ex, string version, bool agreed = false)
    {
        if (!(agreed || Care.Prefs.CrashReports) || AppId.IsDev) return Task.CompletedTask;
        return Task.Run(async () =>
        {
            try
            {
                var p = Build(ex, version);
                var seen = File.Exists(Sent) ? File.ReadAllLines(Sent).Select(l => l.Split('|')).Where(s => s.Length == 3).ToDictionary(s => s[0], s => s) : [];
                int count = 1;
                if (seen.TryGetValue(p.Signature, out var s0))
                {
                    count = int.Parse(s0[2]) + 1;
                    if (DateTime.TryParse(s0[1], null, System.Globalization.DateTimeStyles.RoundtripKind, out var last) && DateTime.UtcNow - last < TimeSpan.FromDays(1))
                    { seen[p.Signature] = [p.Signature, s0[1], count.ToString()]; Save(seen); return; }
                }
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                var r = await http.PostAsync(Endpoint, System.Net.Http.Json.JsonContent.Create(p with { Count = count }));
                if (r.IsSuccessStatusCode) seen[p.Signature] = [p.Signature, DateTime.UtcNow.ToString("O"), "0"];
                Save(seen);
            }
            catch { /* reporting must never cause a second error */ }
        });
    }

    static void Save(Dictionary<string, string[]> seen) =>
        File.WriteAllLines(Sent, seen.Values.TakeLast(200).Select(s => string.Join('|', s)));

}
