using System.Diagnostics;
using System.Text.RegularExpressions;
using Kestrel.Core.History;

namespace Kestrel.Core.Care;

/// <summary>USB selective suspend: Windows may cut power to an idle USB port to save energy, and some receivers and hubs
/// then drop off and come back (the connect/disconnect chime). Turning it off for the current power plan is the usual fix;
/// it costs a little battery on laptops. Journaled with the previous values, so History can put them back.</summary>
public static partial class UsbPower
{
    const string Sub = "2a737441-1930-4402-8d77-b2bebba308a3", Setting = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";

    /// <summary>Current (plugged in, on battery) values: 1 = may suspend, 0 = never. Null if powercfg can't tell.</summary>
    public static (int ac, int dc)? Read()
    {
        var o = Run($"/query SCHEME_CURRENT {Sub} {Setting}");
        // The last two hex values are the AC and DC indexes, whatever the language of the labels.
        var hex = HexLine().Matches(o).Select(m => Convert.ToInt32(m.Groups[1].Value, 16)).ToList();
        return hex.Count >= 2 ? (hex[^2], hex[^1]) : null;
    }

    public static bool IsOn => Read() is { } v && (v.ac != 0 || v.dc != 0);

    public static void TurnOff(Journal j)
    {
        var old = Read() ?? throw new InvalidOperationException(Loc.T("Windows didn't report the USB power setting.", "Windows USB güç ayarını bildirmedi."));
        j.Add(new ChangeRecord
        {
            Title = Loc.T("USB power saving turned off", "USB güç tasarrufu kapatıldı"), Kind = "powercfg",
            Data = { ["sub"] = Sub, ["setting"] = Setting, ["ac"] = old.ac.ToString(), ["dc"] = old.dc.ToString() },
        });
        Set(0, 0);
    }

    public static void Set(int ac, int dc)
    {
        Run($"/setacvalueindex SCHEME_CURRENT {Sub} {Setting} {ac}");
        Run($"/setdcvalueindex SCHEME_CURRENT {Sub} {Setting} {dc}");
        Run("/setactive SCHEME_CURRENT");
    }

    static string Run(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("powercfg.exe", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        var o = p.StandardOutput.ReadToEnd();
        p.WaitForExit(10_000);
        return o;
    }

    [GeneratedRegex(@":\s*0x([0-9a-fA-F]{8})\s*$", RegexOptions.Multiline)]
    private static partial Regex HexLine();
}
