using System.Text.Json;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.Core.Services;

/// <summary>
/// Loads and persists preferences as a single JSON row. Values are validated on
/// read so a manually edited database cannot put the app in an invalid state.
/// </summary>
public sealed class AppSettingsService(ISettingsRepository repository) : IAppSettingsService
{
    private const string SettingsKey = "app.settings";

    private readonly ISettingsRepository repository = repository;

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        string? raw = await repository.GetAsync(SettingsKey, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(raw))
        {
            return new AppSettings();
        }

        try
        {
            AppSettings settings = JsonSerializer.Deserialize(raw, VaultJsonContext.Default.AppSettings)
                ?? new AppSettings();
            return Sanitize(settings);
        }
        catch (JsonException)
        {
            // A corrupted preferences row must never block access to the vault.
            return new AppSettings();
        }
    }

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string json = JsonSerializer.Serialize(Sanitize(settings), VaultJsonContext.Default.AppSettings);
        return repository.SetAsync(SettingsKey, json, cancellationToken);
    }

    private static AppSettings Sanitize(AppSettings settings)
    {
        settings.AutoLockMinutes = Math.Clamp(settings.AutoLockMinutes, 0, 240);
        settings.ClipboardClearSeconds = Math.Clamp(settings.ClipboardClearSeconds, 0, 300);
        settings.PasswordAgeWarningDays = Math.Clamp(settings.PasswordAgeWarningDays, 30, 3650);
        settings.GeneratorDefaults.Length = Math.Clamp(
            settings.GeneratorDefaults.Length,
            PasswordGeneratorOptions.MinimumLength,
            PasswordGeneratorOptions.MaximumLength);

        if (settings.Theme is not ("Default" or "Light" or "Dark"))
        {
            settings.Theme = "Default";
        }

        if (!settings.GeneratorDefaults.IncludeLowercase
            && !settings.GeneratorDefaults.IncludeUppercase
            && !settings.GeneratorDefaults.IncludeDigits
            && !settings.GeneratorDefaults.IncludeSymbols)
        {
            settings.GeneratorDefaults.IncludeLowercase = true;
        }

        return settings;
    }
}
