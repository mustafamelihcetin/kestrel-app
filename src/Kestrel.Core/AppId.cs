namespace Kestrel.Core;

/// <summary>
/// What this copy calls itself. The development copy (built with -p:Dev=true) has its own name, settings and
/// system entries, so it never touches the released copy on the same PC.
/// </summary>
public static class AppId
{
#if DEV
    public static bool IsDev => true;
    public const string Name = "Kestrel Dev";
#else
    public static bool IsDev => false;
    public const string Name = "Kestrel";
#endif
}
