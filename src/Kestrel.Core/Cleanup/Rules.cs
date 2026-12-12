namespace Kestrel.Core.Cleanup;

/// <summary>The built-in cleaners. Every root is a cache or temp folder that programs rebuild.</summary>
public static class Rules
{
    static string Env(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
    static readonly string Local = Env(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Roaming = Env(Environment.SpecialFolder.ApplicationData);
    static readonly string Win = Env(Environment.SpecialFolder.Windows);
    static readonly string ProgData = Env(Environment.SpecialFolder.CommonApplicationData);
    static readonly string Home = Env(Environment.SpecialFolder.UserProfile);

    static IEnumerable<string> Chromium(string userData) =>
        new[] { @"Cache\Cache_Data", "Code Cache", "GPUCache", @"Service Worker\CacheStorage" }
            .SelectMany(sub => Expand(Path.Combine(userData, "*", sub)));

    /// <summary>Expands one "*" folder segment: "...\User Data\*\Cache" -> every profile.</summary>
    public static IEnumerable<string> Expand(string pattern)
    {
        int star = pattern.IndexOf('*');
        if (star < 0) { if (Directory.Exists(pattern)) yield return pattern; yield break; }
        var parent = Path.GetDirectoryName(pattern[..(star + 1)])!;
        var rest = pattern[(star + 1)..].TrimStart('\\');
        if (!Directory.Exists(parent)) yield break;
        IEnumerable<string> dirs;
        try { dirs = Directory.EnumerateDirectories(parent).ToList(); } catch (UnauthorizedAccessException) { yield break; }
        foreach (var d in dirs)
            foreach (var r in Expand(Path.Combine(d, rest))) yield return r;
    }

    public static List<CleanTarget> All() =>
    [
        new()
        {
            Id = "user-temp", Category = CleanCategory.Windows, DefaultOn = true, MinAgeHours = 24,
            Name = Loc.T("Your temporary files", "Geçici dosyaların"),
            Description = Loc.T("Left behind by installers and apps. Files from the last day are kept.", "Kurulum ve uygulamalardan kalanlar. Son bir günün dosyaları korunur."),
            Roots = () => [Path.GetTempPath()],
        },
        new()
        {
            Id = "windows-temp", Category = CleanCategory.Windows, DefaultOn = true, MinAgeHours = 24, NeedsAdmin = true,
            Name = Loc.T("Windows temporary files", "Windows geçici dosyaları"),
            Description = Loc.T("System-wide temporary folder.", "Sistem genelindeki geçici klasör."),
            Roots = () => [Path.Combine(Win, "Temp")],
        },
        new()
        {
            Id = "wer", Category = CleanCategory.Windows, DefaultOn = true,
            Name = Loc.T("Error reports", "Hata raporları"),
            Description = Loc.T("Copies of crash reports already sent to Microsoft or never needed.", "Microsoft'a gönderilmiş ya da hiç gerekmeyen çökme raporlarının kopyaları."),
            Roots = () => [Path.Combine(Local, @"Microsoft\Windows\WER"), Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(ProgData, @"Microsoft\Windows\WER\ReportQueue")],
        },
        new()
        {
            Id = "crash-dumps", Category = CleanCategory.Windows, DefaultOn = true,
            Name = Loc.T("App crash dumps", "Uygulama çökme dökümleri"),
            Description = Loc.T("Memory dumps written when an app crashed.", "Bir uygulama çöktüğünde yazılan bellek dökümleri."),
            Roots = () => [Path.Combine(Local, "CrashDumps")],
        },
        new()
        {
            Id = "minidumps", Category = CleanCategory.Windows, DefaultOn = false, NeedsAdmin = true,
            Name = Loc.T("Blue-screen dumps", "Mavi ekran dökümleri"),
            Description = Loc.T("Needed to find out why Windows crashed. Keep them while you are still investigating.", "Windows'un neden çöktüğünü bulmak için gerekir. Araştırma sürerken sakla."),
            Caution = Loc.T("Crashlens and WinDbg read these files.", "Crashlens ve WinDbg bu dosyaları okur."),
            Roots = () => [Path.Combine(Win, "Minidump")],
        },
        new()
        {
            Id = "delivery-opt", Category = CleanCategory.Windows, DefaultOn = true, NeedsAdmin = true,
            Name = Loc.T("Delivery Optimization cache", "Teslim İyileştirme önbelleği"),
            Description = Loc.T("Update pieces Windows keeps to share with other PCs.", "Windows'un diğer bilgisayarlarla paylaşmak için tuttuğu güncelleme parçaları."),
            Roots = () => [Path.Combine(Win, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")],
        },
        new()
        {
            Id = "wu-download", Category = CleanCategory.Windows, DefaultOn = false, NeedsAdmin = true, MinAgeHours = 72,
            Name = Loc.T("Downloaded Windows updates", "İndirilmiş Windows güncellemeleri"),
            Description = Loc.T("Installed updates' download files. Clean after updates have finished.", "Kurulmuş güncellemelerin indirme dosyaları. Güncellemeler bitince temizle."),
            Caution = Loc.T("Don't clean while Windows Update is installing.", "Windows Update kurulum yaparken temizleme."),
            Roots = () => [Path.Combine(Win, @"SoftwareDistribution\Download")],
        },
        new()
        {
            Id = "thumbs", Category = CleanCategory.Windows, DefaultOn = false, Recursive = false, FilePattern = "thumbcache_*.db",
            Name = Loc.T("Thumbnail cache", "Küçük resim önbelleği"),
            Description = Loc.T("Explorer rebuilds thumbnails as you browse; folders may feel slower for a while.", "Explorer küçük resimleri gezdikçe yeniden oluşturur; klasörler bir süre yavaş gelebilir."),
            Roots = () => [Path.Combine(Local, @"Microsoft\Windows\Explorer")],
        },
        new()
        {
            Id = "shaders", Category = CleanCategory.Apps, DefaultOn = false,
            Caution = Loc.T("Games may stutter for a while as shaders are rebuilt.", "Gölgelendiriciler yeniden oluşturulurken oyunlar bir süre takılabilir."),
            Name = Loc.T("Graphics shader caches", "Grafik gölgelendirici önbellekleri"),
            Description = Loc.T("DirectX, NVIDIA and AMD shader caches. Games rebuild them on first launch.", "DirectX, NVIDIA ve AMD gölgelendirici önbellekleri. Oyunlar ilk açılışta yeniden oluşturur."),
            Roots = () => new[] { "D3DSCache", @"NVIDIA\DXCache", @"NVIDIA\GLCache", @"AMD\DxCache", @"AMD\DxcCache", @"AMD\VkCache" }
                .Select(p => Path.Combine(Local, p)).Where(Directory.Exists),
        },
        new()
        {
            Id = "chromium", Category = CleanCategory.Browsers, DefaultOn = true,
            Name = Loc.T("Chrome, Edge and Brave caches", "Chrome, Edge ve Brave önbellekleri"),
            Description = Loc.T("Saved copies of web pages. Logins, history and bookmarks are not touched.", "Web sayfalarının kayıtlı kopyaları. Oturumlar, geçmiş ve yer imlerine dokunulmaz."),
            Caution = Loc.T("Files a running browser is using are skipped.", "Açık tarayıcının kullandığı dosyalar atlanır."),
            Roots = () => new[] { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data", @"Vivaldi\User Data" }
                .SelectMany(p => Chromium(Path.Combine(Local, p))),
        },
        new()
        {
            Id = "firefox", Category = CleanCategory.Browsers, DefaultOn = true,
            Name = Loc.T("Firefox cache", "Firefox önbelleği"),
            Description = Loc.T("Saved copies of web pages.", "Web sayfalarının kayıtlı kopyaları."),
            Roots = () => Expand(Path.Combine(Local, @"Mozilla\Firefox\Profiles\*\cache2")),
        },
        new()
        {
            Id = "chat-apps", Category = CleanCategory.Apps, DefaultOn = true,
            Name = Loc.T("Discord, Teams and Slack caches", "Discord, Teams ve Slack önbellekleri"),
            Description = Loc.T("Cached images and code. Messages stay on their servers.", "Önbelleğe alınmış görseller ve kod. Mesajlar sunucularında kalır."),
            Roots = () => new[] { "discord", "Slack", @"Microsoft\Teams" }
                .SelectMany(app => new[] { @"Cache\Cache_Data", "Code Cache", "GPUCache" }.Select(s => Path.Combine(Roaming, app, s)))
                .Where(Directory.Exists),
        },
        new()
        {
            Id = "dev-caches", Category = CleanCategory.Developer, DefaultOn = false,
            Name = Loc.T("Package manager caches", "Paket yöneticisi önbellekleri"),
            Description = Loc.T("npm, NuGet HTTP, pip and Yarn download caches. Packages download again when needed.", "npm, NuGet HTTP, pip ve Yarn indirme önbellekleri. Paketler gerektiğinde yeniden iner."),
            Roots = () => new[] { Path.Combine(Local, "npm-cache"), Path.Combine(Local, @"NuGet\v3-cache"), Path.Combine(Local, @"pip\cache"), Path.Combine(Local, @"Yarn\Cache") }
                .Where(Directory.Exists),
        },
        new()
        {
            Id = "gradle", Category = CleanCategory.Developer, DefaultOn = false,
            Name = Loc.T("Gradle caches", "Gradle önbellekleri"),
            Description = Loc.T("Android and Java build caches. The next build will be slower.", "Android ve Java derleme önbellekleri. Sonraki derleme daha yavaş olur."),
            Roots = () => [Path.Combine(Home, @".gradle\caches")],
        },
        new()
        {
            Id = "recycle", Category = CleanCategory.Windows, DefaultOn = false, IsRecycleBin = true,
            Name = Loc.T("Recycle Bin", "Geri Dönüşüm Kutusu"),
            Description = Loc.T("Files you deleted. Emptying it is permanent.", "Sildiğin dosyalar. Boşaltmak kalıcıdır."),
            Roots = () => [],
        },
    ];
}
