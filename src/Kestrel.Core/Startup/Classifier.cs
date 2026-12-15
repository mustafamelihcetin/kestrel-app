using System.Diagnostics;
using System.Security.Cryptography.X509Certificates;

namespace Kestrel.Core.Startup;

public static class Classifier
{
    static readonly string WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    static readonly string[] AdminOnly = [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)];

    /// <summary>Pure rule, so it can be tested. <paramref name="validSignature"/>: Windows checked the embedded signature
    /// (intact file, trusted chain). Only then does the signer's name count; a company name in the file proves nothing,
    /// except for Windows' own catalog-signed files in the Windows folder, which only admins can write to.</summary>
    public static TrustClass Classify(string? path, bool exists, string publisher, bool validSignature)
    {
        if (string.IsNullOrEmpty(path) || !exists) return TrustClass.Missing;
        bool ms = publisher.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        bool inWindows = path.StartsWith(WinDir + "\\", StringComparison.OrdinalIgnoreCase)
                         && !path.StartsWith(WinDir + @"\Temp\", StringComparison.OrdinalIgnoreCase); // anyone can write to Windows\Temp
        if (ms && inWindows) return TrustClass.Windows;
        // Catalog-signed Microsoft programs (Defender and the like) in Program Files, which also only admins can write to.
        if (ms && !validSignature && AdminOnly.Any(pf => pf.Length > 3 && path.StartsWith(pf + "\\", StringComparison.OrdinalIgnoreCase))) return TrustClass.Microsoft;
        if (!validSignature) return TrustClass.Unsigned;
        return ms ? TrustClass.Microsoft : TrustClass.Signed;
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
                // The name is read only from a signature Windows accepts: intact file, trusted chain.
                if (Authenticode.IsValid(path!))
                {
#pragma warning disable SYSLIB0057 // the signature was verified above; this only reads the signer's name
                    var cert = X509Certificate.CreateFromSignedFile(path!);
#pragma warning restore SYSLIB0057
                    publisher = SimpleName(cert.Subject);
                    signed = true;
                }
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
