using System.Diagnostics;
using System.Security.Principal;

namespace Kestrel.Core;

public static class Elevation
{
    public static bool IsAdmin { get; } = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Runs a command line in a visible, elevated console so the user sees its output.</summary>
    public static bool RunElevatedConsole(string commandLine)
    {
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", $"/k {commandLine}") { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // the user said no
    }

    /// <summary>Starts this program again as administrator. Returns false if the user declined.</summary>
    public static bool RestartElevated(string args = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
