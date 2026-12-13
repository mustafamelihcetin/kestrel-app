namespace Kestrel.Core;

/// <summary>Turns an error into a GitHub issue the user can choose to send. Nothing leaves the PC on its own;
/// the user's name and folders are masked before the text is shown to them in the browser.</summary>
public static class CrashReport
{
    public const string Repo = "https://github.com/mustafamelihcetin/kestrel-app";

    public static string Mask(string text)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 3) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        foreach (var n in new[] { Environment.UserName, Environment.MachineName })
            if (n.Length > 2) text = System.Text.RegularExpressions.Regex.Replace(text, System.Text.RegularExpressions.Regex.Escape(n), "<redacted>", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return text;
    }

    public static string IssueUrl(Exception ex, string version)
    {
        var body = Mask($"**Kestrel** {version} · Windows {Environment.OSVersion.Version}\n\n**What I was doing:**\n\n\n```\n{ex}\n```");
        if (body.Length > 6000) body = body[..5990] + "\n```";
        return $"{Repo}/issues/new?title={Uri.EscapeDataString(Mask("Crash: " + ex.GetType().Name + ": " + ex.Message))}&body={Uri.EscapeDataString(body)}";
    }
}
