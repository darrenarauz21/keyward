using Keyward.App.Services;

namespace Keyward.App.Infrastructure;

/// <summary>
/// Boundary for the <c>async void</c> handlers WinUI requires for events.
///
/// An exception escaping such a handler has no caller to catch it: it reaches the
/// application's last-resort handler, which locks the vault and lets the process die.
/// A failed dialog should not cost the user their session, so every handler that can
/// fail runs through here, where the failure is recorded and reported instead.
/// </summary>
internal static class UiFailureBoundary
{
    /// <summary>Runs a UI operation, reporting any failure rather than ending the process.</summary>
    /// <param name="context">Where the failure happened, for the diagnostics file.</param>
    /// <param name="operation">The work the event handler wanted to do.</param>
    internal static async Task GuardAsync(string context, Func<Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        try
        {
            await operation();
        }
        catch (Exception exception)
        {
            // Deliberately broad: this is the outermost frame of a UI event, and the
            // alternative to catching here is process termination.
            DiagnosticsLog.Record(context, exception);
            await ReportAsync();
        }
    }

    private static async Task ReportAsync()
    {
        try
        {
            await AppHost.Resolve<IDialogService>()
                .ShowMessageAsync("App_Error_Title", "App_Error_Unexpected");
        }
        catch (Exception exception)
        {
            // The report itself failing must not start the cycle again.
            DiagnosticsLog.Record("UiFailureBoundary.Report", exception);
        }
    }
}
