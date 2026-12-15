using Kestrel.Core.Memory;

namespace Kestrel.Tests;

public class MemoryNeedTests
{
    static ProcessMemory P(string name, bool window, string? path = null) => new(name, name, 1, 100, window, [1], path);
    static readonly HashSet<string> NoStartup = new(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void A_program_with_a_window_is_in_use() =>
        Assert.Equal(Need.InUse, MemoryInfo.Judge(P("OneDrive", true, @"C:\x\OneDrive.exe"), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"C:\x\OneDrive.exe" }));

    [Fact]
    public void A_windowless_program_that_started_with_windows_can_go() =>
        Assert.Equal(Need.AtStartup, MemoryInfo.Judge(P("Spotify", false, @"C:\x\Spotify.exe"), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"c:\X\spotify.exe" }));

    [Theory]
    [InlineData("GoogleUpdate")]
    [InlineData("MicrosoftEdgeUpdate")]
    [InlineData("crashpad_handler")]
    public void Idle_updaters_and_crash_reporters_are_unneeded(string name) =>
        Assert.Equal(Need.Unneeded, MemoryInfo.Judge(P(name, false), NoStartup));

    [Fact]
    public void Anything_else_without_a_window_is_background() =>
        Assert.Equal(Need.Background, MemoryInfo.Judge(P("PowerToys", false), NoStartup));
}
