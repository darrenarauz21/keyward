using System.Globalization;

namespace Keyward.App.Services;

/// <summary>
/// Resolves user facing strings. Every visible literal in the UI goes through
/// this service so the app can ship in additional languages without code changes.
/// </summary>
public interface ILocalizationService
{
    /// <summary>Languages the application ships with, as BCP-47 tags.</summary>
    IReadOnlyList<string> AvailableLanguages { get; }

    /// <summary>Currently applied language tag.</summary>
    string CurrentLanguage { get; }

    /// <summary>Selects the language used for subsequent lookups. Empty follows the operating system.</summary>
    void SetLanguage(string? languageTag);

    /// <summary>Returns the string for <paramref name="key"/>, or the key itself when it is missing.</summary>
    string GetString(string key);

    /// <summary>Returns a formatted string using the current culture.</summary>
    string GetString(string key, params object[] arguments);

    CultureInfo CurrentCulture { get; }
}
