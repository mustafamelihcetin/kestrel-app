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
    /// <summary>Came from the user-writable journal of a session without admin rights: when Kestrel runs as admin
    /// it only undoes such a record if that needs no admin rights (a value under HKCU).</summary>
    public bool Untrusted { get; set; }
}

/// <summary>Append-only list of changes, saved as JSON under %LocalAppData%\Kestrel.</summary>
public sealed class Journal
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    readonly string _path;
    readonly object _lock = new();

    public List<ChangeRecord> Records { get; private set; } = [];

    public static Journal Shared { get; } = Open();

    /// <summary>As admin: the protected journal, taking in what sessions without admin rights recorded meanwhile.
    /// The very first move trusts the existing journal (it was written by Kestrel before this protection existed).</summary>
    static Journal Open()
    {
        var user = AppData.File("journal.json");
        if (AppData.SecureRoot is not { } secure) return new Journal(user);
        var path = Path.Combine(secure, "journal.json");
        bool first = !File.Exists(path);
        var j = new Journal(path);
        if (File.Exists(user))
        {
            try
            {
                var add = JsonSerializer.Deserialize<List<ChangeRecord>>(File.ReadAllText(user)) ?? [];
                var known = j.Records.Select(r => r.Id).ToHashSet();
                var fresh = add.Where(r => !known.Contains(r.Id)).ToList();
                foreach (var r in fresh) r.Untrusted |= !first;
                if (fresh.Count > 0) j.AddRange(fresh);
                File.Move(user, user + ".moved", overwrite: true);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { }
        }
        j.AdoptBackups(secure);
        return j;
    }

    /// <summary>Trusted records whose .reg backup still sits in the user's folder (made before the protected folder
    /// existed): copy the file into the protected folder once, so an admin undo never reads a file the user can change.</summary>
    void AdoptBackups(string secure)
    {
        var dir = Path.Combine(secure, "backups");
        bool changed = false;
        lock (_lock)
        {
            foreach (var r in Records.Where(r => r.Kind == "reg-import" && !r.Undone && !r.Untrusted))
            {
                var file = r.Data.GetValueOrDefault("file");
                if (file is null || IsUnder(file, secure) || !File.Exists(file)) continue;
                // The old copy sat where any program could change it: take it only if it still holds nothing but its own key.
                if (r.Data.GetValueOrDefault("key") is not { Length: > 0 } key || !Apps.RegistryBackup.OnlyUnder(file, key)) { r.Untrusted = true; changed = true; continue; }
                try
                {
                    Directory.CreateDirectory(dir);
                    var copy = Path.Combine(dir, $"{Guid.NewGuid():N}-{Path.GetFileName(file)}"); // old names could clash
                    File.Copy(file, copy, overwrite: true);
                    r.Data["file"] = copy;
                    r.Data["sha256"] = Apps.RegistryBackup.Hash(copy);
                    changed = true;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            if (changed) Save();
        }
    }

    public static bool IsUnder(string file, string dir) =>
        Path.GetFullPath(file).StartsWith(Path.GetFullPath(dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    void AddRange(List<ChangeRecord> rs)
    {
        lock (_lock) { Records.AddRange(rs); Records.Sort((a, b) => a.Time.CompareTo(b.Time)); Save(); }
    }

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

    /// <summary>Takes back a record whose change then failed, so History never lists something that didn't happen.</summary>
    public void Remove(ChangeRecord r)
    {
        lock (_lock) { Records.Remove(r); _removed.Add(r.Id); Save(); }
        Changed?.Invoke();
    }

    readonly HashSet<string> _removed = [];

    public void MarkUndone(ChangeRecord r)
    {
        lock (_lock) { r.Undone = true; Save(); }
        Changed?.Invoke();
    }

    /// <summary>The latest change still in effect for a given entry or target id.</summary>
    public ChangeRecord? LatestFor(string target)
    {
        lock (_lock) return Records.LastOrDefault(r => !r.Undone && r.Data.TryGetValue("target", out var t) && t == target);
    }

    /// <summary>Another Kestrel process (the weekly clean-up, a second window) may have written the same file meanwhile:
    /// under a lock shared by all processes, take in its records first, then write through a unique temp file.</summary>
    void Save()
    {
        using var guard = CrossProcess.Take(_path);
        try
        {
            if (File.Exists(_path))
            {
                var disk = JsonSerializer.Deserialize<List<ChangeRecord>>(File.ReadAllText(_path)) ?? [];
                var mine = Records.ToDictionary(r => r.Id);
                bool added = false;
                foreach (var d in disk)
                {
                    if (mine.TryGetValue(d.Id, out var m)) { if (d.Undone) m.Undone = true; }
                    else if (!_removed.Contains(d.Id)) { Records.Add(d); added = true; }
                }
                if (added) Records.Sort((a, b) => a.Time.CompareTo(b.Time));
            }
        }
        catch (JsonException) { } // a damaged file was set aside on load; ours replaces it
        var tmp = $"{_path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Records, Options));
        File.Move(tmp, _path, overwrite: true);
    }

    /// <summary>A named mutex per journal file. If it can't be opened (made by a process with other rights), carry on:
    /// each journal file is written by one kind of session, so that only costs the cross-process guard.</summary>
    sealed class CrossProcess : IDisposable
    {
        readonly Mutex? _m;
        CrossProcess(Mutex? m) => _m = m;

        public static CrossProcess Take(string path)
        {
            var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToLowerInvariant())))[..16];
            try
            {
                var m = new Mutex(false, @"Local\Kestrel.Journal." + id);
                try { m.WaitOne(TimeSpan.FromSeconds(10)); } catch (AbandonedMutexException) { }
                return new CrossProcess(m);
            }
            catch (UnauthorizedAccessException) { return new CrossProcess(null); }
        }

        public void Dispose()
        {
            if (_m is null) return;
            try { _m.ReleaseMutex(); } catch (ApplicationException) { }
            _m.Dispose();
        }
    }
}
