using System.Text.Json;

namespace Kestrel.Core.History;

/// <summary>One change Kestrel made, with everything needed to put it back.</summary>
public sealed class ChangeRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime Time { get; set; } = DateTime.Now;
    /// <summary>What the user sees: "Disabled Steam at startup".</summary>
    public string Title { get; set; } = "";
    /// <summary>Which undo handler applies; see <see cref="Undo"/>.</summary>
    public string Kind { get; set; } = "";
    public Dictionary<string, string?> Data { get; set; } = [];
    public bool CanUndo { get; set; } = true;
    public bool Undone { get; set; }
    /// <summary>Changes made together (one click) share a group and can be undone together.</summary>
    public string? Group { get; set; }
}

/// <summary>Append-only list of changes, saved as JSON under %LocalAppData%\Kestrel.</summary>
public sealed class Journal
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    readonly string _path;
    readonly object _lock = new();

    public List<ChangeRecord> Records { get; private set; } = [];

    public static Journal Shared { get; } = new(AppData.File("journal.json"));

    public Journal(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path)) Records = JsonSerializer.Deserialize<List<ChangeRecord>>(File.ReadAllText(path)) ?? [];
        }
        catch (JsonException)
        {
            // Keep a damaged journal aside rather than losing it silently.
            File.Copy(path, path + ".damaged", overwrite: true);
            Records = [];
        }
    }

    public event Action? Changed;

    public ChangeRecord Add(ChangeRecord r)
    {
        lock (_lock) { Records.Add(r); Save(); }
        Changed?.Invoke();
        return r;
    }

    public void MarkUndone(ChangeRecord r)
    {
        lock (_lock) { r.Undone = true; Save(); }
        Changed?.Invoke();
    }

    /// <summary>The latest change still in effect for a given entry or target id.</summary>
    public ChangeRecord? LatestFor(string target) =>
        Records.LastOrDefault(r => !r.Undone && r.Data.TryGetValue("target", out var t) && t == target);

    void Save()
    {
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Records, Options));
        File.Move(tmp, _path, overwrite: true);
    }
}
