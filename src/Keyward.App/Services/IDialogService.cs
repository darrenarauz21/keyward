using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Services;

/// <summary>Shows modal dialogs anchored to the active window.</summary>
public interface IDialogService
{
    /// <summary>Sets the element whose XamlRoot dialogs attach to.</summary>
    void SetHost(FrameworkElement host);

    Task ShowMessageAsync(string titleKey, string messageKey);

    Task<bool> ShowConfirmationAsync(string titleKey, string messageKey, string confirmKey, string cancelKey);

    Task<ContentDialogResult> ShowAsync(ContentDialog dialog);
}

/// <inheritdoc />
public sealed class DialogService(ILocalizationService localization) : IDialogService
{
    private readonly ILocalizationService localization = localization;
    private FrameworkElement? host;

    public void SetHost(FrameworkElement host) => this.host = host;

    public async Task ShowMessageAsync(string titleKey, string messageKey)
    {
        var dialog = new ContentDialog
        {
            Title = localization.GetString(titleKey),
            Content = localization.GetString(messageKey),
            CloseButtonText = localization.GetString("Common_Close"),
            DefaultButton = ContentDialogButton.Close,
        };

        await ShowAsync(dialog);
    }

    public async Task<bool> ShowConfirmationAsync(
        string titleKey,
        string messageKey,
        string confirmKey,
        string cancelKey)
    {
        var dialog = new ContentDialog
        {
            Title = localization.GetString(titleKey),
            Content = localization.GetString(messageKey),
            PrimaryButtonText = localization.GetString(confirmKey),
            CloseButtonText = localization.GetString(cancelKey),
            DefaultButton = ContentDialogButton.Close,
        };

        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    public async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);

        if (host?.XamlRoot is null)
        {
            throw new InvalidOperationException("No dialog host has been registered.");
        }

        dialog.XamlRoot = host.XamlRoot;
        dialog.RequestedTheme = host.ActualTheme;

        return await dialog.ShowAsync();
    }
}
