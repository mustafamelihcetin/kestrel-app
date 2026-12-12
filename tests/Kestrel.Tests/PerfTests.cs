using System.Diagnostics;
using Kestrel.Core.Startup;

namespace Kestrel.Tests;

/// <summary>ISO/IEC 25010 performance targets from docs/DESIGN.md.</summary>
public class PerfTests
{
    [Fact]
    public void Startup_scan_finishes_within_three_seconds()
    {
        Scanner.ScanAll(); // warm-up (JIT, COM)
        var sw = Stopwatch.StartNew();
        Scanner.ScanAll();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"took {sw.ElapsedMilliseconds} ms");
    }
}
