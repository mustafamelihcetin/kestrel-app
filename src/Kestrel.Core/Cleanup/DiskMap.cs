using System.IO.Enumeration;

namespace Kestrel.Core.Cleanup;

public sealed record DiskItem(string Name, string Path, long Bytes, bool IsFolder, long Files);

/// <summary>What takes space under a folder: its direct children with their total sizes.
/// Junctions and symlinks are not followed, so nothing is counted twice.</summary>
public static class DiskMap
{
    static readonly EnumerationOptions Opts = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <summary>Lists children at once (folders with size -1), then reports each folder as it is measured.</summary>
    public static List<DiskItem> Listing(string folder)
    {
        var shallow = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            var top = new DirectoryInfo(folder);
            return top.GetDirectories("*", shallow).Select(d => new DiskItem(d.Name, d.FullName, -1, true, 0))
                .Concat(top.GetFiles("*", shallow).Select(f => new DiskItem(f.Name, f.FullName, f.Length, false, 1))).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return []; }
    }

    public static void Measure(IEnumerable<DiskItem> folders, Action<DiskItem> done, CancellationToken ct)
    {
        Parallel.ForEach(folders, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount }, d =>
        {
            var (bytes, count) = Size(d.Path, ct);
            done(d with { Bytes = bytes, Files = count });
        });
    }

    public static List<DiskItem> Children(string folder, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var items = new System.Collections.Concurrent.ConcurrentBag<DiskItem>();
        var top = new DirectoryInfo(folder);
        DirectoryInfo[] dirs; FileInfo[] files;
        try
        {
            var shallow = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            dirs = top.GetDirectories("*", shallow);
            files = top.GetFiles("*", shallow);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return []; }

        foreach (var f in files) items.Add(new DiskItem(f.Name, f.FullName, f.Length, false, 1));
        Parallel.ForEach(dirs, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Environment.ProcessorCount }, d =>
        {
            progress?.Report(d.Name);
            var (bytes, count) = Size(d.FullName, ct);
            items.Add(new DiskItem(d.Name, d.FullName, bytes, true, count));
        });
        return items.OrderByDescending(i => i.Bytes).ToList();
    }

    public static (long bytes, long files) Size(string folder, CancellationToken ct = default)
    {
        long bytes = 0, files = 0;
        try
        {
            var e = new FileSystemEnumerable<long>(folder, (ref FileSystemEntry en) => en.Length, Opts)
            {
                ShouldIncludePredicate = (ref FileSystemEntry en) => !en.IsDirectory,
            };
            foreach (var len in e)
            {
                bytes += len; files++;
                if ((files & 4095) == 0) ct.ThrowIfCancellationRequested();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or DirectoryNotFoundException) { }
        return (bytes, files);
    }
}
