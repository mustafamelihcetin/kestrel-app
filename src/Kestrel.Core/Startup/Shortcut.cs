namespace Kestrel.Core.Startup;

/// <summary>Resolves .lnk files through the Windows Script Host shell object.</summary>
public static class Shortcut
{
    public static (string? target, string? args) Resolve(string file)
    {
        if (!file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return (file, null);
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t is null) return (null, null);
            dynamic shell = Activator.CreateInstance(t)!;
            dynamic sc = shell.CreateShortcut(file);
            string target = sc.TargetPath, args = sc.Arguments;
            return (string.IsNullOrEmpty(target) ? null : target, args);
        }
        catch { return (null, null); }
    }
}
