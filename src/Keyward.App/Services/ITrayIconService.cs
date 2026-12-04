namespace Keyward.App.Services;

/// <summary>
/// Notification area icon. Closing the window parks the application here with the
/// vault locked, so it stays one click away without leaving an open vault on screen.
/// </summary>
public interface ITrayIconService
{
    /// <summary>True while the icon is registered with the shell.</summary>
    bool IsVisible { get; }

    /// <summary>The user asked to bring the window back.</summary>
    event EventHandler? RestoreRequested;

    /// <summary>The user chose to quit from the tray menu.</summary>
    event EventHandler? ExitRequested;

    /// <summary>Registers the icon for the given window. Safe to call more than once.</summary>
    void Attach(IntPtr windowHandle);

    /// <summary>
    /// Registers the icon. Returns false when the shell refused it: the caller must
    /// not hide its window in that case, or the application vanishes with no way back.
    /// </summary>
    bool Show();

    void Hide();
}
