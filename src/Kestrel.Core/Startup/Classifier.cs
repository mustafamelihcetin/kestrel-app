using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;

namespace Kestrel.Core.Startup;

public static class Classifier
{
    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>Pure rule, so it can be tested: where the file is and who says they made it.</summary>
    public static TrustClass Classify(string? path, bool exists, string publisher, bool embeddedSignature)
    {
        if (string.IsNullOrEmpty(path) || !exists) return TrustClass.Missing;
        bool ms = publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        if (ms && path.StartsWith(WinDir, StringComparison.OrdinalIgnoreCase)) return TrustClass.Windows;
        if (ms) return TrustClass.Microsoft;
        return embeddedSignature ? TrustClass.Signed : TrustClass.Unsigned;
    }

    /// <summary>Reads publisher and class from the file. Windows' own files are catalog-signed, so a
    /// missing embedded signature under %windir% with a Microsoft company name still counts as Windows.</summary>
    public static void Fill(AutostartEntry e)
    {
        var path = e.ImagePath;
        bool exists = !string.IsNullOrEmpty(path) && File.Exists(path);
        string publisher = "";
        bool signed = false;
        if (exists)
        {
            try
            {
#pragma warning disable SYSLIB0057 // only reading the signer's name, not trusting it
                var cert = X509Certificate.CreateFromSignedFile(path!);
#pragma warning restore SYSLIB0057
                publisher = SimpleName(cert.Subject);
                signed = true;
            }
            catch { /* not signed */ }
            if (publisher == "")
            {
                try
                {
                    var v = FileVersionInfo.GetVersionInfo(path!);
                    publisher = v.CompanyName?.Trim() ?? "";
                    if (string.IsNullOrEmpty(e.Description)) e.Description = v.FileDescription?.Trim() ?? "";
                }
                catch { }
            }
            else if (string.IsNullOrEmpty(e.Description))
            {
                try { e.Description = FileVersionInfo.GetVersionInfo(path!).FileDescription?.Trim() ?? ""; } catch { }
            }
        }
        e.Publisher = publisher;
        e.Trust = Classify(path, exists, publisher, signed);
    }

    /// <summary>"CN=Valve Corp., O=Valve Corp., L=Bellevue" -> "Valve Corp."</summary>
    public static string SimpleName(string subject)
    {
        foreach (var part in subject.Split(','))
        {
            var p = part.Trim();
            if (p.StartsWith("CN=", StringComparison.OrdinalIgnoreCase)) return p[3..].Trim('"');
        }
        return subject;
    }
}
