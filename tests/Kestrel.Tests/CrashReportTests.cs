using Kestrel.Core;
using Xunit;

namespace Kestrel.Tests;

public class CrashReportTests
{
    static Exception Thrown(string message)
    {
        try { throw new InvalidOperationException(message); }
        catch (Exception ex) { return ex; }
    }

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
    public void Report_carries_no_name_or_folders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var p = CrashReport.Build(Thrown($@"Can't open {profile}\Documents\private notes.txt for {Environment.UserName}"), "1.0.0");
        foreach (var field in new[] { p.Message, p.Stack })
        {
            Assert.DoesNotContain(profile, field, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Environment.UserName, field, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("private notes", field);
        }
        Assert.Contains("<path>", p.Message);
        Assert.Equal("System.InvalidOperationException", p.Type);
    }

    [Fact]
    public void Same_error_same_signature_whatever_the_message()
    {
        Exception Make(string m) => Thrown(m);
        Assert.Equal(CrashReport.Build(Make("a"), "1").Signature, CrashReport.Build(Make("b"), "1").Signature);
        Assert.Equal(16, CrashReport.Build(Make("a"), "1").Signature.Length);
    }
}
