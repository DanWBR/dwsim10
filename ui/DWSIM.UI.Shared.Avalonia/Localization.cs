using System.Collections.Concurrent;
using System.Globalization;
using DWSIM.Localization;

namespace DWSIM.UI.Shared.Avalonia;

/// <summary>
/// The <c>"Text".Localize()</c> helper of the Avalonia interface. It reads the catalogs of
/// <see cref="L10n"/> (the .po files of <c>locales/</c>), and it gives back the English text when
/// the catalogs don't carry it, so that a missing entry never blanks the interface.
/// </summary>
public static class Localization
{
    private static readonly ConcurrentDictionary<string, string> _fallback = new();

    /// <summary>Hard-codes a translation that the catalogs don't carry.</summary>
    public static void Register(string key, string value) => _fallback[key] = value;

    /// <summary>
    /// Sets the language of the interface at start: the catalogs follow it, and so does the UI
    /// culture of the threads (the culture of the numbers stays as it is).
    /// </summary>
    public static void SetCulture(string cultureName)
    {
        L10n.SetLanguage(cultureName);
        try
        {
            var culture = CultureInfo.GetCultureInfo(L10n.Language);
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }
        catch (CultureNotFoundException) { /* the pseudo-language has no .NET culture */ }
    }

    public static string Localize(this string source)
    {
        if (string.IsNullOrEmpty(source)) return source;
        if (_fallback.TryGetValue(source, out var direct)) return direct;
        return L10n.T(source);
    }
}
