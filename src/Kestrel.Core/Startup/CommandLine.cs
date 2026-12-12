namespace Kestrel.Core.Startup;

/// <summary>Finds the program file inside a command line the way Windows would.</summary>
public static class CommandLine
{
    public static string? ExtractPath(string? command, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var raw = ExtractRaw(command, exists);
        return raw is null ? null : Resolve(raw, exists);
    }

    static string? ExtractRaw(string? command, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(command)) return null;
        var cmd = Environment.ExpandEnvironmentVariables(command.Trim());

        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            return Normalize(end > 1 ? cmd[1..end] : cmd.Trim('"'));
        }

        // rundll32 foo.dll,Entry -> the dll is what matters
        var lower = cmd.ToLowerInvariant();
        foreach (var host in new[] { "rundll32.exe ", "rundll32 " })
        {
            int i = lower.IndexOf(host, StringComparison.Ordinal);
            if (i >= 0)
            {
                var rest = cmd[(i + host.Length)..].Trim().Trim('"');
                int comma = rest.IndexOf(',');
                return Normalize(comma > 0 ? rest[..comma].Trim('"') : rest);
            }
        }

        // Unquoted with spaces: grow token by token until a file exists ("C:\Program Files\X\x.exe -a").
        var parts = cmd.Split(' ');
        for (int n = 1; n <= parts.Length; n++)
        {
            var candidate = string.Join(' ', parts[..n]);
            if (exists(candidate)) return Normalize(candidate);
            if (!candidate.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && exists(candidate + ".exe"))
                return Normalize(candidate + ".exe");
        }
        // Nothing exists: the first token that looks like a file, so the entry can be flagged missing.
        var exe = Array.FindIndex(parts, p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
        return Normalize(exe >= 0 ? string.Join(' ', parts[..(exe + 1)]) : parts[0]);
    }

    /// <summary>A bare file name ("explorer.exe") is looked up like Windows does: System32, Windows, PATH.</summary>
    public static string Resolve(string p, Func<string, bool> exists)
    {
        if (p.Length == 0 || p.Contains('\\') || p.Contains('/')) return p;
        var name = p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || p.Contains('.') ? p : p + ".exe";
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var dirs = new[] { Environment.SystemDirectory, win }
            .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries));
        foreach (var d in dirs)
        {
            var c = Path.Combine(Environment.ExpandEnvironmentVariables(d.Trim()), name);
            if (exists(c)) return c;
        }
        return p;
    }

    static string Normalize(string p)
    {
        p = p.Trim();
        if (p.StartsWith(@"\??\")) p = p[4..];
        var sysRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (p.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(sysRoot, p[12..]);
        else if (p.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(sysRoot, p);
        return p;
    }
}
