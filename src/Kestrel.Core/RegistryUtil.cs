using Microsoft.Win32;

namespace Kestrel.Core;

/// <summary>Small helpers to read and write registry values by "HKCU\..." style paths, and to
/// remember a value's previous state for undo.</summary>
public static class RegistryUtil
{
    public static (RegistryKey root, string sub) Split(string path)
    {
        int i = path.IndexOf('\\');
        var hive = i < 0 ? path : path[..i];
        var sub = i < 0 ? "" : path[(i + 1)..];
        RegistryKey root = hive.ToUpperInvariant() switch
        {
            "HKCU" or "HKEY_CURRENT_USER" => Registry.CurrentUser,
            "HKLM" or "HKEY_LOCAL_MACHINE" => Registry.LocalMachine,
            "HKCR" or "HKEY_CLASSES_ROOT" => Registry.ClassesRoot,
            "HKU" or "HKEY_USERS" => Registry.Users,
            _ => throw new ArgumentException("Unknown hive: " + hive),
        };
        return (root, sub);
    }

    public static RegistryKey? Open(string path, bool write = false, RegistryView view = RegistryView.Registry64)
    {
        var (root, sub) = Split(path);
        using var baseKey = RegistryKey.OpenBaseKey(root == Registry.CurrentUser ? RegistryHive.CurrentUser
            : root == Registry.LocalMachine ? RegistryHive.LocalMachine
            : root == Registry.ClassesRoot ? RegistryHive.ClassesRoot : RegistryHive.Users, view);
        return write ? baseKey.CreateSubKey(sub, true) : baseKey.OpenSubKey(sub);
    }

    public static bool KeyExists(string path)
    {
        using var k = Open(path);
        return k is not null;
    }

    /// <summary>Snapshot of a value, so it can be restored exactly (including "did not exist").</summary>
    public static Dictionary<string, string?> Capture(string keyPath, string name)
    {
        using var k = Open(keyPath);
        var d = new Dictionary<string, string?> { ["key"] = keyPath, ["name"] = name, ["keyExisted"] = (k is not null).ToString() };
        var v = k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (v is null) { d["existed"] = "False"; return d; }
        d["existed"] = "True";
        d["kind"] = k!.GetValueKind(name).ToString();
        d["value"] = Encode(v);
        return d;
    }

    public static void Restore(Dictionary<string, string?> d)
    {
        var keyPath = d["key"]!; var name = d["name"]!;
        if (d.GetValueOrDefault("existed") == "True")
        {
            using var k = Open(keyPath, write: true)!;
            var kind = Enum.Parse<RegistryValueKind>(d["kind"]!);
            k.SetValue(name, Decode(d["value"]!, kind), kind);
        }
        else
        {
            using (var k = Open(keyPath, write: false) is null ? null : Open(keyPath, write: true))
                k?.DeleteValue(name, throwOnMissingValue: false);
            if (d.GetValueOrDefault("keyExisted") == "False") DeleteKeyIfEmpty(keyPath);
        }
    }

    public static void Set(string keyPath, string name, object value, RegistryValueKind kind)
    {
        using var k = Open(keyPath, write: true)!;
        k.SetValue(name, value, kind);
    }

    public static void DeleteKeyIfEmpty(string keyPath)
    {
        var (root, sub) = Split(keyPath);
        using (var k = Open(keyPath))
            if (k is null || k.ValueCount > 0 && !(k.ValueCount == 1 && Equals(k.GetValue(""), "")) || k.SubKeyCount > 0) return;
        int i = sub.LastIndexOf('\\');
        // Tidying only: an empty key is harmless, and some policy keys (e.g. Widgets' Dsh) can't be deleted
        // even by admins. A refusal here must never fail the change it belongs to.
        try
        {
            using var parent = Open(keyPath[..keyPath.LastIndexOf('\\')], write: true);
            parent?.DeleteSubKeyTree(sub[(i + 1)..], throwOnMissingSubKey: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            ErrorLog.Write(ex, "Leave empty key " + keyPath);
        }
    }

    internal static string Encode(object v) => v switch
    {
        byte[] b => Convert.ToBase64String(b),
        string[] a => string.Join('\0', a),
        _ => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    internal static object Decode(string s, RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.Binary => Convert.FromBase64String(s),
        RegistryValueKind.DWord => unchecked((int)long.Parse(s)),
        RegistryValueKind.QWord => long.Parse(s),
        RegistryValueKind.MultiString => s.Split('\0'),
        _ => s,
    };
}
