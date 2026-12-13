using System.Globalization;

namespace Kestrel.Core;

/// <summary>English or Turkish, picked from the Windows display language.</summary>
public static class Loc
{
    public static bool IsTurkish { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr";

    /// <summary>Dates and numbers in the language the UI is shown in (Windows' format language can differ).</summary>
    public static CultureInfo Culture => IsTurkish ? CultureInfo.GetCultureInfo("tr-TR") : CultureInfo.GetCultureInfo("en-US");

    public static string T(string en, string tr) => IsTurkish ? tr : en;
}
