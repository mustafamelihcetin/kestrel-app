namespace Kestrel.Core.Startup;

/// <summary>
/// The flag Task Manager writes under Explorer\StartupApproved: 12 bytes, first byte even = enabled,
/// odd = disabled, then the FILETIME of the change. The Run value itself is left untouched.
/// </summary>
public static class StartupApproved
{
    public const string UserKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    public static bool IsEnabled(byte[]? value) => value is null || value.Length == 0 || (value[0] & 1) == 0;

    public static byte[] Disabled(DateTime utc)
    {
        var b = new byte[12];
        b[0] = 0x03;
        BitConverter.GetBytes(utc.ToFileTimeUtc()).CopyTo(b, 4);
        return b;
    }

    public static byte[] Enabled() => [0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>Which StartupApproved subkey belongs to a Run key.</summary>
    public static string SubkeyFor(string runKeyPath) =>
        runKeyPath.Contains("WOW6432Node", StringComparison.OrdinalIgnoreCase) ? "Run32" : "Run";
}
