using System.Runtime.InteropServices;

namespace Kestrel.Core.Startup;

/// <summary>Loads "@%SystemRoot%\system32\foo.dll,-123" style strings services use for names.</summary>
public static partial class Indirect
{
    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHLoadIndirectString(string source, [Out] char[] output, int size, IntPtr reserved);

    public static string? Load(string? s)
    {
        if (string.IsNullOrEmpty(s) || !s.StartsWith('@')) return s;
        var buf = new char[1024];
        if (SHLoadIndirectString(s, buf, buf.Length, IntPtr.Zero) != 0) return null;
        return new string(buf, 0, Array.IndexOf(buf, '\0') is var i and >= 0 ? i : buf.Length);
    }
}
