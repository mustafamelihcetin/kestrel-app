namespace Kestrel.Core;

public static class Format
{
    public static string Bytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} B" : $"{v:0.#} {units[u]}";
    }

    public static string Seconds(double ms) => ms >= 60_000
        ? Loc.T($"{ms / 60_000:0.#} min", $"{ms / 60_000:0.#} dk")
        : Loc.T($"{ms / 1000:0.#} s", $"{ms / 1000:0.#} sn");
}
