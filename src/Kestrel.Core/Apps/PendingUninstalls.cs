using System.Text.Json;

namespace Kestrel.Core.Apps;

/// <summary>Uninstalls that were started but hadn't finished when Kestrel stopped waiting: Steam and other launchers
/// hand the job to themselves and return at once, and the user may confirm minutes later. Kept on disk so a later
/// start of Kestrel still notices when the program is gone, records it and offers what it left behind.</summary>
public static class PendingUninstalls
{
    sealed record Entry(InstalledApp App, DateTime Since);

    static string FilePath => AppData.File("pending-uninstalls.json");
    static readonly object Gate = new();

    static List<Entry> Read()
    {
        try { return JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(FilePath)) ?? []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    static void Write(List<Entry> list)
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(list)); } catch (IOException) { }
    }

    public static void Add(InstalledApp app)
    {
        lock (Gate)
        {
            var list = Read().Where(e => e.App.RegistryKey != app.RegistryKey).ToList();
            list.Add(new(app, DateTime.Now));
            Write(list);
        }
    }

    public static void Remove(InstalledApp app)
    {
        lock (Gate) Write(Read().Where(e => e.App.RegistryKey != app.RegistryKey).ToList());
    }

    /// <summary>Still waiting, newest first. After two days an entry is dropped: the user cancelled it.</summary>
    public static List<InstalledApp> All()
    {
        lock (Gate)
        {
            var list = Read();
            var fresh = list.Where(e => DateTime.Now - e.Since < TimeSpan.FromDays(2)).ToList();
            if (fresh.Count != list.Count) Write(fresh);
            return fresh.OrderByDescending(e => e.Since).Select(e => e.App).ToList();
        }
    }
}
