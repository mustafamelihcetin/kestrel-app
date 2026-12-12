using System.Globalization;

namespace Kestrel.Core;

/// <summary>English or Turkish, picked from the Windows display language.</summary>
public static class Loc
{
    public static bool IsTurkish { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

    public static string T(string en, string tr) => IsTurkish ? tr : en;
}
