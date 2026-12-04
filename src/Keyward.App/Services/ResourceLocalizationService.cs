using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Keyward.App.Services;

/// <summary>
/// MRT Core backed implementation. Strings live in <c>Strings/{language}/Resources.resw</c>
/// and are compiled into <c>resources.pri</c> at build time.
/// </summary>
public sealed class ResourceLocalizationService : ILocalizationService
{
    private const string ResourceMapName = "Resources";

    private readonly ResourceManager resourceManager = new();
    private ResourceMap? resourceMap;
    private ResourceContext context;

    public ResourceLocalizationService()
    {
        context = resourceManager.CreateResourceContext();
        CurrentLanguage = string.Empty;
        CurrentCulture = CultureInfo.CurrentUICulture;
        resourceMap = TryGetResourceMap();
    }

    public IReadOnlyList<string> AvailableLanguages { get; } = ["en-US", "es-ES"];

    public string CurrentLanguage { get; private set; }

    public CultureInfo CurrentCulture { get; private set; }

    public void SetLanguage(string? languageTag)
    {
        string resolved = string.IsNullOrWhiteSpace(languageTag)
            ? CultureInfo.InstalledUICulture.Name
            : languageTag;

        if (!AvailableLanguages.Contains(resolved, StringComparer.OrdinalIgnoreCase))
        {
            resolved = AvailableLanguages.FirstOrDefault(language =>
                language.StartsWith(
                    resolved.Split('-')[0],
                    StringComparison.OrdinalIgnoreCase))
                ?? AvailableLanguages[0];
        }

        CurrentLanguage = string.IsNullOrWhiteSpace(languageTag) ? string.Empty : resolved;
        CurrentCulture = CultureInfo.GetCultureInfo(resolved);

        context = resourceManager.CreateResourceContext();
        context.QualifierValues["Language"] = resolved;

        CultureInfo.DefaultThreadCurrentCulture = CurrentCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CurrentCulture;
    }

    public string GetString(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        try
        {
            resourceMap ??= TryGetResourceMap();
            ResourceCandidate? candidate = resourceMap?.TryGetValue(key, context);
            return candidate?.ValueAsString ?? key;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            // A missing resource must never take the application down.
            return key;
        }
    }

    public string GetString(string key, params object[] arguments)
    {
        string format = GetString(key);
        return arguments.Length == 0
            ? format
            : string.Format(CurrentCulture, format, arguments);
    }

    private ResourceMap? TryGetResourceMap()
    {
        try
        {
            return resourceManager.MainResourceMap.TryGetSubtree(ResourceMapName);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
