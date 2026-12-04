using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.Core.Models;
using Microsoft.UI.Xaml.Controls;

namespace Keyward.App.Views;

/// <summary>Shows a freshly issued set of recovery codes. They are never shown again.</summary>
public sealed partial class RecoveryCodesDialog : ContentDialog
{
    private readonly IClipboardService clipboard;
    private readonly string codesText;

    public RecoveryCodesDialog(RecoveryCodeSet codes)
    {
        ArgumentNullException.ThrowIfNull(codes);

        clipboard = AppHost.Resolve<IClipboardService>();
        codesText = string.Join(Environment.NewLine, codes.Codes);

        InitializeComponent();

        CodesList.ItemsSource = codes.Codes;
        PrimaryButtonClick += OnCopyRequested;
        Closed += OnClosed;
    }

    private void OnCopyRequested(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // Keep the dialog open so the user can still write the codes down.
        args.Cancel = true;
        clipboard.CopyPlain(codesText);
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        PrimaryButtonClick -= OnCopyRequested;
        Closed -= OnClosed;
    }
}
