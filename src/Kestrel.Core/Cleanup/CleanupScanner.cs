using System.Runtime.InteropServices;

namespace Kestrel.Core.Cleanup;

public static partial class CleanupScanner
{
    static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = false, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public static TargetScan Scan(CleanTarget t, CancellationToken ct = default)
    {
        var s = new TargetScan { Target = t };
        if (t.IsRecycleBin) { (s.Bytes, s.Files) = RecycleBin.Query(); return s; }
        foreach (var root in t.Roots())
            foreach (var f in Files(root, t, ct))
            {
                s.Bytes += f.Length; s.Files++;
            }
        if (t.NeedsAdmin && !Elevation.IsAdmin && s.Files == 0) s.Denied = t.Roots().Any(Directory.Exists);
        return s;
    }

    /// <summary>Files eligible for removal under one root. Never follows junctions or symlinks.</summary>
    internal static IEnumerable<FileInfo> FilesUnder(string root, CleanTarget t, CancellationToken ct) => Files(root, t, ct);

    internal static IEnumerable<FileInfo> Files(string root, CleanTarget t, CancellationToken ct)
    {
        if (!Directory.Exists(root) || (t.NeedsAdmin && !IsPlainPath(root))) yield break; // admin runs: no linked root at all
        var cutoff = DateTime.Now.AddHours(-t.MinAgeHours);
        var stack = new Stack<DirectoryInfo>();
        stack.Push(new DirectoryInfo(root));
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var d = stack.Pop();
            FileInfo[] files; DirectoryInfo[] dirs;
            try { files = t.FilePattern.Split(';').SelectMany(p => d.GetFiles(p, Walk)).DistinctBy(f => f.FullName).ToArray(); dirs = t.Recursive ? d.GetDirectories("*", Walk) : []; }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { continue; }
            foreach (var f in files)
                if (t.MinAgeHours == 0 || f.LastWriteTime < cutoff) yield return f;
            foreach (var sub in dirs) stack.Push(sub);
        }
    }

    /// <summary>The files a cleaner would remove, largest first, for the "see files" view.</summary>
    public static List<FileInfo> ListFiles(CleanTarget t, int max = 5000, CancellationToken ct = default) =>
        t.IsRecycleBin ? [] : t.Roots().SelectMany(r => Files(r, t, ct)).OrderByDescending(f => f.Length).Take(max).ToList();

    public static CleanResult Clean(CleanTarget t, CancellationToken ct = default) => Clean(t, null, ct);

    /// <summary>Cleans, leaving out the files the user unticked.</summary>
    public static CleanResult Clean(CleanTarget t, IReadOnlySet<string>? keep, CancellationToken ct = default)
    {
        if (t.IsRecycleBin)
        {
            var (bytes, count) = RecycleBin.Query();
            return RecycleBin.Empty() ? new(bytes, count, 0) : new(0, 0, count);
        }
        long freed = 0; int deleted = 0, skipped = 0;
        foreach (var root in t.Roots().ToList())
        {
            foreach (var f in Files(root, t, ct).ToList())
            {
                if (keep is not null && keep.Contains(f.FullName)) continue; // the user chose to keep it
                // Between the scan and now a folder on the way could have been swapped for a link elsewhere.
                if (!StillUnder(root, f)) { skipped++; continue; }
                try
                {
                    long len = f.Length;
                    if (f.IsReadOnly) f.IsReadOnly = false;
                    f.Delete();
                    freed += len; deleted++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped++; } // in use
            }
            if (t.Recursive) RemoveEmptyDirs(root, isRoot: true);
        }
        return new(freed, deleted, skipped);
    }

    /// <summary>True when no folder from the drive down to <paramref name="dir"/> is a junction or symlink.
    /// Windows' own profile links (e.g. "Application Data") are never part of a clean root.</summary>
    internal static bool IsPlainPath(string dir)
    {
        try
        {
            for (var d = new DirectoryInfo(Path.GetFullPath(dir)); d.Parent is not null; d = d.Parent)
                if (d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The file is still a plain file inside the root, reached without passing through any link.</summary>
    internal static bool StillUnder(string root, FileInfo f)
    {
        try
        {
            var full = Path.GetFullPath(f.FullName);
            var r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            if (!full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) return false;
            for (var d = new DirectoryInfo(Path.GetDirectoryName(full)!); d.FullName.Length > r.Length - 1; d = d.Parent!) // the folders below the root
            {
                if (!d.Exists || d.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
                if (d.Parent is null) break;
            }
            f.Refresh();
            return f.Exists && !f.Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Removes empty folders below the root, never the root itself.</summary>
    static void RemoveEmptyDirs(string dir, bool isRoot)
    {
        try
        {
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", Walk).ToList())
            {
                if (new DirectoryInfo(sub).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                RemoveEmptyDirs(sub, false);
            }
            if (!isRoot && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Size of what the default cleaners would remove, for the overview. Stops early on huge trees.</summary>
    public static long QuickEstimate()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        long total = 0;
        try
        {
            // Exactly what Quick clean will remove (Maintenance.SafeTargets), so every screen shows one and the same figure.
            Parallel.ForEach(Care.Maintenance.SafeTargets(), new ParallelOptions { CancellationToken = cts.Token },
                t =>
                {
                    // Minus what Quick clean keeps until the user has looked (videos, zip copies, folders in use).
                    long bytes = Scan(t, cts.Token).Bytes;
                    if (bytes > 0)
                        bytes -= FileGroups.List(t, int.MaxValue, cts.Token).Where(g => !g.Safe).SelectMany(g => g.Files).Sum(f => { try { return f.Length; } catch (IOException) { return 0L; } });
                    Interlocked.Add(ref total, Math.Max(0, bytes));
                });
        }
        catch (OperationCanceledException) { }
        return total;
    }
}

public static partial class RecycleBin
{
    // Natural alignment on x64 (24 bytes); Pack = 4 made it 20 and Windows answered E_INVALIDARG, so the bin always read as empty.
    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [LibraryImport("shell32.dll", EntryPoint = "SHQueryRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);

    [LibraryImport("shell32.dll", EntryPoint = "SHEmptyRecycleBinW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    public static (long bytes, int items) Query()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.i64Size, (int)info.i64NumItems) : (0, 0);
    }

    /// <summary>No confirmation dialog (Kestrel already asked), no progress UI, no sound.</summary>
    public static bool Empty() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) is 0 or unchecked((int)0x8000FFFF);
}
