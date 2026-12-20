namespace Kestrel.Core;

/// <summary>The page a second start (or the desktop card) wants from the Kestrel already running. Only a page name, read once
/// and only while fresh: an admin Kestrel may read it, so nothing else is accepted.</summary>
public static class PageRequest
{
    static string FilePath => AppData.File("open-page.txt");

    public static void Write(string page)
    {
        if (!Care.AdminTask.IsPageKey(page)) return;
        try { File.WriteAllText(FilePath, page); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static string? Take()
    {
        try
        {
            var f = new FileInfo(FilePath);
            if (!f.Exists) return null;
            string? page = f.Length < 64 && DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromSeconds(30) ? File.ReadAllText(f.FullName).Trim() : null;
            f.Delete();
            return page is not null && Care.AdminTask.IsPageKey(page) ? page : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}
