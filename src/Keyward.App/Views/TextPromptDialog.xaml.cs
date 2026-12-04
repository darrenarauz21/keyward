using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>Asks for one line of text. Used for the identity label and contact names.</summary>
public sealed partial class TextPromptDialog : ContentDialog
{
    public TextPromptDialog(string titleKey, string explanationKey, string headerKey)
    {
        InitializeComponent();

        ILocalizationService localization = AppHost.Resolve<ILocalizationService>();

        Title = localization.GetString(titleKey);
        ExplanationText.Text = localization.GetString(explanationKey);
        InputBox.Header = localization.GetString(headerKey);

        IsPrimaryButtonEnabled = false;
    }

    /// <summary>The text entered, or the suggestion this dialog was opened with.</summary>
    public string Value
    {
        get => InputBox.Text.Trim();
        set
        {
            InputBox.Text = value ?? string.Empty;
            InputBox.SelectAll();
        }
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) =>
        IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(InputBox.Text);
}
