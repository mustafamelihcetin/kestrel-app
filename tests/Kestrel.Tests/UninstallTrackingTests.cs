using Kestrel.Core;
using Kestrel.Core.Apps;

namespace Kestrel.Tests;

/// <summary>Tests that point AppData.Root elsewhere for a moment: run alone, never beside tests that write there.</summary>
[CollectionDefinition("AppDataRoot", DisableParallelization = true)]
public class AppDataRootCollection;

/// <summary>Uninstalls that a launcher finishes later (Steam, Gameforge): recognised, remembered, forgotten when done.</summary>
[Collection("AppDataRoot")]
public class UninstallTrackingTests
{
    static InstalledApp App(string uninstall, string key = @"HKCU\Software\KestrelTests\NoSuchApp") =>
        new() { Name = "Game", UninstallString = uninstall, RegistryKey = key };

    [Theory]
    [InlineData("\"C:\\Program Files (x86)\\Steam\\steam.exe\" steam://uninstall/1234", "Steam")]
    [InlineData("\"C:\\Program Files (x86)\\GameforgeClient\\gfclient.exe\" gfclient://uninstall?game=fab1&region=tr-TR", "Gameforge")]
    [InlineData("\"C:\\Program Files\\Epic Games\\Launcher\\EpicGamesLauncher.exe\" com.epicgames.launcher://uninstall/x", "Epic Games")]
    public void Launchers_are_recognised(string cmd, string launcher) => Assert.Equal(launcher, InstalledApps.Launcher(App(cmd)));

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\unins000.exe\"")]
    [InlineData("MsiExec.exe /X{12345678-1234-1234-1234-123456789012}")]
    public void Ordinary_uninstallers_are_not_launchers(string cmd) => Assert.Null(InstalledApps.Launcher(App(cmd)));

    [Fact]
    public void A_pending_uninstall_is_remembered_until_removed()
    {
        var old = AppData.Root;
        AppData.Root = Path.Combine(Path.GetTempPath(), "kestrel-pending-" + Guid.NewGuid().ToString("N"));
        try
        {
            var a = App("x", @"HKCU\Software\KestrelTests\A");
            PendingUninstalls.Add(a);
            PendingUninstalls.Add(a); // twice: still one
            Assert.Single(PendingUninstalls.All(), x => x.RegistryKey == a.RegistryKey);
            PendingUninstalls.Remove(a);
            Assert.Empty(PendingUninstalls.All());
        }
        finally { try { Directory.Delete(AppData.Root, true); } catch (IOException) { } AppData.Root = old; }
    }
}
