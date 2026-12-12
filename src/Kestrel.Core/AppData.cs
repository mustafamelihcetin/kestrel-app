namespace Kestrel.Core;

/// <summary>Where Kestrel keeps its own state. Never inside the repository.</summary>
public static class AppData
{
    /// <summary>Installed from the Microsoft Store (MSIX): the Store updates it, and it lives under WindowsApps.</summary>
    public static bool IsStore => Environment.ProcessPath?.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) == true;

    public static string Root { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kestrel");

    public static string File(string name)
    {
        Directory.CreateDirectory(Root);
        return Path.Combine(Root, name);
    }

    public static string Dir(string name)
    {
        var d = Path.Combine(Root, name);
        Directory.CreateDirectory(d);
        return d;
    }
}
