namespace Kestrel.Core.Cleanup;

/// <summary>Files a cleaner would remove, grouped by where they come from, in words a person recognises.</summary>
public sealed record FileGroup(string Label, string Folder, List<FileInfo> Files)
{
    /// <summary>True when Folder is one subfolder of a clean root, not the root itself.</summary>
    public bool Subfolder { get; init; }
    public long Bytes => Files.Sum(f => f.Length);
    /// <summary>Plain-words note on what this is and whether it is safe.</summary>
    public string Advice { get; init; } = "";
    /// <summary>False when the user should look first; such groups start unticked.</summary>
    public bool Safe { get; init; } = true;
}

public static class FileGroups
{
    static readonly (string Token, string Name)[] Apps =
    [
        (@"\Google\Chrome\", "Chrome"), (@"\Microsoft\Edge\", "Edge"), (@"\BraveSoftware\", "Brave"), (@"\Vivaldi\", "Vivaldi"),
        (@"\Mozilla\Firefox\", "Firefox"), (@"\discord\", "Discord"), (@"\Slack\", "Slack"), (@"\Microsoft\Teams\", "Teams"),
        (@"\NVIDIA\", "NVIDIA"), (@"\AMD\", "AMD"), (@"\D3DSCache\", "DirectX"),
    ];

    static string TopFolder(string root, string file)
    {
        var rel = Path.GetRelativePath(root, file).Split('\\');
        return rel.Length > 1 ? Path.Combine(root, rel[0]) : root;
    }

    /// <summary>A readable label for one file found under <paramref name="root"/>.</summary>
    public static string Label(string root, string file, bool manyRoots = false)
    {
        var app = Apps.FirstOrDefault(a => file.Contains(a.Token, StringComparison.OrdinalIgnoreCase)).Name;
        if (app is not null)
        {
            var kind = file.Contains(@"\Code Cache\", StringComparison.OrdinalIgnoreCase) ? Loc.T("code cache", "kod önbelleği")
                : file.Contains(@"\GPUCache\", StringComparison.OrdinalIgnoreCase) ? Loc.T("graphics cache", "grafik önbelleği")
                : file.Contains(@"\Service Worker\", StringComparison.OrdinalIgnoreCase) ? Loc.T("offline site data", "sitelerin çevrimdışı verileri")
                : file.Contains("Cache", StringComparison.OrdinalIgnoreCase) ? Loc.T("cache", "önbellek")
                : Path.GetFileName(root.TrimEnd('\\'));
            var label = $"{app} · {kind}";
            var i = file.IndexOf(@"\User Data\", StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                var profile = file[(i + 11)..].Split('\\')[0];
                if (!profile.Equals("Default", StringComparison.OrdinalIgnoreCase)) label += $" ({profile})";
            }
            return label;
        }
        var rel = Path.GetRelativePath(root, file).Split('\\');
        var leaf = Path.GetFileName(root.TrimEnd('\\'));
        if (rel.Length > 1) { var n = Readable(rel[0]); return manyRoots ? $"{leaf} · {n}" : n; }
        return manyRoots ? leaf : Loc.T("Files directly in the folder", "Klasördeki tek tek dosyalar");
    }

    static readonly System.Text.RegularExpressions.Regex ZipCopy = new(@"^\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?_(.+?\.zip)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    static readonly System.Text.RegularExpressions.Regex RandomTail = new(@"[-_.][0-9A-Za-z]{5,8}$");
    static readonly System.Text.RegularExpressions.Regex Random = new(@"^(\{?[0-9a-f-]{32,38}\}?|[0-9a-f]{12,}|tmp[0-9A-Za-z]{3,}|_?MEI\d+)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Turns folder names like "{guid}_photos.zip" or "chrome-devtools-mcp-7ktuho" into something readable.</summary>
    public static string Readable(string folder)
    {
        if (folder.Equals("claude", StringComparison.OrdinalIgnoreCase)) return Loc.T("Claude Code work files", "Claude Code çalışma dosyaları");
        var z = ZipCopy.Match(folder);
        if (z.Success) return Loc.T($"Opened from a zip: {z.Groups[1].Value}", $"Zip'ten açılan: {z.Groups[1].Value}");
        if (Random.IsMatch(folder)) return Loc.T("Randomly named folders", "Rastgele adlı klasörler");
        var t = RandomTail.Replace(folder, "");
        return t.Length >= 3 && t != folder && t.Any(char.IsLetter) && RandomTail.Match(folder).Value.Any(char.IsDigit) ? t : folder;
    }

    static readonly HashSet<string> Personal = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mov", ".mp4", ".mkv", ".avi", ".jpg", ".jpeg", ".png", ".heic", ".gif", ".mp3", ".wav", ".m4a",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".psd", ".zip", ".rar", ".7z",
    };
    static readonly HashSet<string> Setup = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".msi", ".msix", ".msp", ".cab" };

    /// <summary>What a group is and whether it is safe, judged from its files.</summary>
    public static FileGroup Judge(FileGroup g, DateTime now)
    {
        bool cache = g.Label.Contains('·') || g.Label.Contains("cache", StringComparison.OrdinalIgnoreCase) || g.Label.Contains("önbellek", StringComparison.OrdinalIgnoreCase);
        long personal = g.Files.Where(f => Personal.Contains(f.Extension)).Sum(f => f.Length);
        bool recent = g.Subfolder && Directory.Exists(g.Folder) && now - Directory.GetLastWriteTime(g.Folder) < TimeSpan.FromHours(6);
        if (g.Label == Loc.T("Claude Code work files", "Claude Code çalışma dosyaları")) return g with { Safe = false, Advice = Loc.T(
            "Scratch folders of Claude Code sessions. Safe once those sessions are closed; an open session may still be using them.",
            "Claude Code oturumlarının geçici çalışma klasörleri. Oturumlar kapalıysa güvenle silinir; açık bir oturum hâlâ kullanıyor olabilir.") };
        if (g.Files.Any(f => f.FullName.Contains(@"\Service Worker\", StringComparison.OrdinalIgnoreCase))) return g with { Safe = false, Advice = Loc.T(
            "Pages and data sites saved to work offline. Some web apps keep things here you haven't synced; clean only if you don't use them offline.",
            "Sitelerin çevrimdışı çalışmak için sakladığı sayfa ve veriler. Bazı web uygulamaları henüz eşitlenmemiş verilerini burada tutar; çevrimdışı kullanmıyorsan sil.") };
        bool zip = g.Label.StartsWith(Loc.T("Opened from a zip", "Zip'ten açılan"));
        if (zip) return g with { Safe = false, Advice = Loc.T(
            "Windows copied these out of a zip you opened. The originals are still in the zip, but have a look if you are not sure.",
            "Gezgin'de açtığın bir zip'ten Windows'un çıkardığı kopyalar. Asılları zip'in içinde duruyor; emin değilsen bir bak.") };
        if (personal > 0 && personal * 4 >= g.Bytes && !cache) return g with { Safe = false, Advice = Loc.T(
            "Contains videos, photos or documents. Usually copies, but check before cleaning.",
            "İçinde video, fotoğraf ya da belge var. Genelde kopyadır ama silmeden önce bir bak.") };
        if (cache) return g with { Advice = Loc.T(
            "Downloaded copies the app makes again when needed. Safe to clean; things may load a little slower once.",
            "Uygulamanın gerektiğinde yeniden oluşturduğu kopyalar. Güvenle silinir; ilk açılış biraz yavaş olabilir.") };
        if (recent) return g with { Safe = false, Advice = Loc.T(
            "A program used this folder in the last few hours and may still need it. Better to leave it until it is closed.",
            "Bir program bu klasörü son birkaç saatte kullandı, hâlâ ihtiyacı olabilir. Program kapanana kadar bırakmak daha iyi.") };
        if (g.Files.Sum(f => Setup.Contains(f.Extension) ? f.Length : 0) * 2 >= g.Bytes) return g with { Advice = Loc.T(
            "Leftover installers and updates that already ran. Safe to clean.",
            "Kurulumu bitmiş eski kurulum ve güncelleme dosyaları. Güvenle silinir.") };
        return g with { Advice = Loc.T("Temporary files programs left behind. Safe to clean.", "Programların geride bıraktığı geçici dosyalar. Güvenle silinir.") };
    }

    /// <summary>Groups, largest first; files inside largest first.</summary>
    public static List<FileGroup> List(CleanTarget t, int max = 20000, CancellationToken ct = default)
    {
        if (t.IsRecycleBin) return [];
        var roots = t.Roots().ToList();
        var pairs = roots.SelectMany(r => CleanupScanner.FilesUnder(r, t, ct).Select(f => (r, f)))
                         .OrderByDescending(p => p.f.Length).Take(max);
        var now = DateTime.Now;
        return pairs.GroupBy(p => Label(p.r, p.f.FullName, roots.Count > 1), StringComparer.OrdinalIgnoreCase)
                    .Select(g => { var top = TopFolder(g.First().r, g.First().f.FullName); return Judge(new FileGroup(g.Key, top, g.Select(p => p.f).ToList()) { Subfolder = !string.Equals(top, g.First().r, StringComparison.OrdinalIgnoreCase) && g.All(p => p.f.FullName.StartsWith(top + "\\", StringComparison.OrdinalIgnoreCase)) }, now); })
                    .OrderByDescending(g => g.Bytes).ToList();
    }
}
