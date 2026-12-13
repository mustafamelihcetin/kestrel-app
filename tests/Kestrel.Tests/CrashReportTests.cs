using Kestrel.Core;
using Xunit;
namespace Kestrel.Tests;
public class CrashReportTests
{
    [Fact]
    public void Hides_user_folder_and_name()
    {
        var p = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\x.txt";
        var m = CrashReport.Mask($"at {p} by {Environment.UserName} on {Environment.MachineName}");
        Assert.DoesNotContain(Environment.UserName, m, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.MachineName, m, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("%USERPROFILE%", m);
    }
    [Fact]
    public void Url_is_bounded_and_masked()
    {
        var u = CrashReport.IssueUrl(new InvalidOperationException(new string('x', 20000) + Environment.UserName), "1.0.0");
        Assert.StartsWith(CrashReport.Repo, u);
        Assert.True(u.Length < 30000);
        Assert.DoesNotContain(Environment.UserName, Uri.UnescapeDataString(u[CrashReport.Repo.Length..]), StringComparison.OrdinalIgnoreCase);
    }
}
