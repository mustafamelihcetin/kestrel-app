namespace Kestrel.Core;

public static class Format
{
    public static string Bytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} B" : string.Create(Loc.Culture, $"{v:0.#} {units[u]}");
    }

    public static string Seconds(double ms) => ms >= 60_000
        ? string.Create(Loc.Culture, $"{ms / 60_000:0.#} {Loc.T("min", "dk")}")
        : string.Create(Loc.Culture, $"{ms / 1000:0.#} {Loc.T("s", "sn")}");
}
