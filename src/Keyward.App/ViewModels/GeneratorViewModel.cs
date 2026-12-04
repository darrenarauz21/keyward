using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Keyward.App.Services;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;

namespace Keyward.App.ViewModels;

/// <summary>Standalone password and passphrase generator.</summary>
public sealed partial class GeneratorViewModel : ObservableViewModel
{
    private readonly IPasswordGenerator generator;
    private readonly IPasswordStrengthEvaluator strengthEvaluator;
    private readonly IAppSettingsService settingsService;
    private readonly IClipboardService clipboardService;
    private readonly ILocalizationService localization;

    private bool isLoading;

    public GeneratorViewModel(
        IPasswordGenerator generator,
        IPasswordStrengthEvaluator strengthEvaluator,
        IAppSettingsService settingsService,
        IClipboardService clipboardService,
        ILocalizationService localization)
    {
        this.generator = generator;
        this.strengthEvaluator = strengthEvaluator;
        this.settingsService = settingsService;
        this.clipboardService = clipboardService;
        this.localization = localization;
    }

    [ObservableProperty]
    private string result = string.Empty;

    [ObservableProperty]
    private PasswordStrengthResult strength = PasswordStrengthResult.Empty;

    [ObservableProperty]
    private bool usePassphrase;

    [ObservableProperty]
    private int length = 20;

    [ObservableProperty]
    private bool includeLowercase = true;

    [ObservableProperty]
    private bool includeUppercase = true;

    [ObservableProperty]
    private bool includeDigits = true;

    [ObservableProperty]
    private bool includeSymbols = true;

    [ObservableProperty]
    private bool excludeAmbiguous = true;

    [ObservableProperty]
    private int wordCount = 5;

    [ObservableProperty]
    private bool capitalizeWords = true;

    [ObservableProperty]
    private bool appendNumber = true;

    [RelayCommand]
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        isLoading = true;

        try
        {
            AppSettings settings = await settingsService.LoadAsync(cancellationToken);
            PasswordGeneratorOptions defaults = settings.GeneratorDefaults;

            Length = defaults.Length;
            IncludeLowercase = defaults.IncludeLowercase;
            IncludeUppercase = defaults.IncludeUppercase;
            IncludeDigits = defaults.IncludeDigits;
            IncludeSymbols = defaults.IncludeSymbols;
            ExcludeAmbiguous = defaults.ExcludeAmbiguous;
        }
        finally
        {
            isLoading = false;
        }

        Regenerate();
    }

    [RelayCommand]
    private void Regenerate()
    {
        try
        {
            Result = UsePassphrase
                ? generator.GeneratePassphrase(WordCount, '-', CapitalizeWords, AppendNumber)
                : generator.Generate(BuildOptions());

            Strength = strengthEvaluator.Evaluate(Result);
            ClearStatus();
        }
        catch (InvalidOperationException)
        {
            Result = string.Empty;
            Strength = PasswordStrengthResult.Empty;
            StatusMessage = localization.GetString("Generator_Error_NoCharacterSet");
        }
    }

    [RelayCommand]
    private async Task CopyAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(Result))
        {
            return;
        }

        AppSettings settings = await settingsService.LoadAsync(cancellationToken);
        clipboardService.CopySensitive(Result, settings.ClipboardClearSeconds);
        StatusMessage = localization.GetString("Generator_Status_Copied", settings.ClipboardClearSeconds);
    }

    [RelayCommand]
    private async Task SaveAsDefaultAsync(CancellationToken cancellationToken)
    {
        AppSettings settings = await settingsService.LoadAsync(cancellationToken);
        settings.GeneratorDefaults = BuildOptions();
        await settingsService.SaveAsync(settings, cancellationToken);
        StatusMessage = localization.GetString("Generator_Status_DefaultsSaved");
    }

    private PasswordGeneratorOptions BuildOptions() => new()
    {
        Length = Length,
        IncludeLowercase = IncludeLowercase,
        IncludeUppercase = IncludeUppercase,
        IncludeDigits = IncludeDigits,
        IncludeSymbols = IncludeSymbols,
        ExcludeAmbiguous = ExcludeAmbiguous,
        RequireEveryEnabledSet = true,
    };

    partial void OnLengthChanged(int value) => RegenerateIfReady();

    partial void OnUsePassphraseChanged(bool value) => RegenerateIfReady();

    partial void OnIncludeLowercaseChanged(bool value) => RegenerateIfReady();

    partial void OnIncludeUppercaseChanged(bool value) => RegenerateIfReady();

    partial void OnIncludeDigitsChanged(bool value) => RegenerateIfReady();

    partial void OnIncludeSymbolsChanged(bool value) => RegenerateIfReady();

    partial void OnExcludeAmbiguousChanged(bool value) => RegenerateIfReady();

    partial void OnWordCountChanged(int value) => RegenerateIfReady();

    partial void OnCapitalizeWordsChanged(bool value) => RegenerateIfReady();

    partial void OnAppendNumberChanged(bool value) => RegenerateIfReady();

    private void RegenerateIfReady()
    {
        if (!isLoading)
        {
            Regenerate();
        }
    }
}
