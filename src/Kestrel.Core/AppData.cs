namespace Kestrel.Core;

/// <summary>Where Kestrel keeps its own state. Never inside the repository.</summary>
public static class AppData
{
    /// <summary>Installed from the Microsoft Store (MSIX): the Store updates it, and it lives under WindowsApps.</summary>
    public static bool IsStore => Environment.ProcessPath?.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>What to save in Run keys and scheduled tasks, and to start Kestrel with. The Store copy's folder changes
    /// with every update, so it uses its fixed command (the "kestrel.exe" alias in the package manifest).</summary>
    public static string LaunchPath => IsStore
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "kestrel.exe")
        : Environment.ProcessPath!;

    public static string Root { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppId.Name);

    /// <summary>History and registry backups when Kestrel runs as admin: %ProgramData%\Kestrel\&lt;user SID&gt;, writable only by
    /// administrators and SYSTEM (the user can read it). A program running without admin rights therefore can't plant
    /// a change that Kestrel would later "undo" with admin rights. Null when not admin or the folder can't be secured.</summary>
    public static string? SecureRoot => _secure.Value;

    static readonly Lazy<string?> _secure = new(() =>
    {
        // Store copies too: a packaged full-trust app writes ProgramData directly (only AppData is redirected).
        if (!Elevation.IsAdmin) return null;
        try
        {
            using var me = System.Security.Principal.WindowsIdentity.GetCurrent();
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), AppId.Name, me.User!.Value);
            var acl = new System.Security.AccessControl.DirectorySecurity();
            acl.SetAccessRuleProtection(true, false); // no inherited rules: ProgramData lets users create and write files
            var inherit = System.Security.AccessControl.InheritanceFlags.ContainerInherit | System.Security.AccessControl.InheritanceFlags.ObjectInherit;
            var none = System.Security.AccessControl.PropagationFlags.None;
            var allow = System.Security.AccessControl.AccessControlType.Allow;
            acl.AddAccessRule(new(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid, null), System.Security.AccessControl.FileSystemRights.FullControl, inherit, none, allow));
            acl.AddAccessRule(new(new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.LocalSystemSid, null), System.Security.AccessControl.FileSystemRights.FullControl, inherit, none, allow));
            acl.AddAccessRule(new(me.User, System.Security.AccessControl.FileSystemRights.ReadAndExecute, inherit, none, allow));
            var parent = Path.GetDirectoryName(dir)!;
            Directory.CreateDirectory(parent);
            var info = Directory.Exists(dir) ? new DirectoryInfo(dir) : System.IO.FileSystemAclExtensions.CreateDirectory(acl, dir);
            info.SetAccessControl(acl); // re-applied each start, in case someone loosened it
            return dir;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or InvalidOperationException) { return null; }
    });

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
