using System.Runtime.InteropServices;
using Keyward.App.Services;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace Keyward.App.Infrastructure;

/// <summary>
/// Everything the shell window needs from Win32 in one place: the tray icon, the
/// close-to-notification-area behaviour, the workstation lock notification, the
/// minimum window size and single-instance activation.
///
/// All of it rides on a single window subclass so there is one place where messages
/// arrive and one thing to dispose.
/// </summary>
internal sealed class ShellWindowIntegration : IDisposable
{
    /// <summary>Broadcast by a second instance to wake the one already running.</summary>
    internal const string ActivationMessageName = "Keyward.Activate.v1";

    private const double BaselineDpi = 96d;

    private readonly IntPtr handle;
    private readonly TrayIconService tray;
    private readonly WindowSubclass subclass;
    private readonly uint activationMessage;
    private readonly int minimumWidth;
    private readonly int minimumHeight;

    private bool sessionNotificationsRegistered;
    private bool disposed;

    internal ShellWindowIntegration(
        Window window,
        TrayIconService tray,
        int minimumWidth,
        int minimumHeight)
    {
        ArgumentNullException.ThrowIfNull(window);

        this.tray = tray ?? throw new ArgumentNullException(nameof(tray));
        this.minimumWidth = minimumWidth;
        this.minimumHeight = minimumHeight;

        handle = WindowNative.GetWindowHandle(window);
        activationMessage = NativeMethods.RegisterWindowMessage(ActivationMessageName);

        tray.Attach(handle);
        tray.RestoreRequested += OnRestoreRequested;

        subclass = new WindowSubclass(handle, OnMessage);

        sessionNotificationsRegistered = NativeMethods.WTSRegisterSessionNotification(
            handle,
            NativeMethods.NOTIFY_FOR_THIS_SESSION);
    }

    /// <summary>Raised when the workstation is locked or the user switches away.</summary>
    internal event EventHandler? SessionLocked;

    /// <summary>
    /// Raised when the user clicks the close button. The handler decides what that
    /// means; leaving <see cref="WindowCloseRequest.Handled"/> false lets the window
    /// close normally.
    /// </summary>
    internal event EventHandler<WindowCloseRequest>? CloseRequested;

    /// <summary>
    /// Raised when the notification area icon or a second instance asks for the
    /// window back. The handler decides what to show, because by then the vault may
    /// have been locked and the shell no longer has anything to display.
    /// </summary>
    internal event EventHandler? RestoreRequested;

    /// <summary>
    /// When true, the close button is intercepted and offered to
    /// <see cref="CloseRequested"/> instead of ending the window. Cleared before a
    /// close that really must go through, such as Exit from the tray menu.
    /// </summary>
    internal bool CloseToNotificationArea { get; set; }

    /// <summary>Brings the window back from the notification area.</summary>
    internal void Restore()
    {
        NativeMethods.ShowWindow(handle, NativeMethods.SW_SHOW);
        NativeMethods.ShowWindow(handle, NativeMethods.SW_RESTORE);
        NativeMethods.SetForegroundWindow(handle);

        IsInNotificationArea = false;
        tray.Hide();
    }

    /// <summary>True while the window is hidden and only the tray icon represents it.</summary>
    internal bool IsInNotificationArea { get; private set; }

    /// <summary>
    /// Hides the window and leaves only the notification area icon.
    ///
    /// The window is hidden only once the shell has accepted the icon. Hiding it
    /// regardless would leave the application running with nothing on screen and no
    /// way back, which reads as a crash.
    /// </summary>
    /// <returns>False when the icon could not be registered and the window stayed put.</returns>
    internal bool MoveToNotificationArea()
    {
        if (IsInNotificationArea)
        {
            return true;
        }

        if (!tray.Show())
        {
            DiagnosticsLog.Record(
                "Shell",
                "No se pudo mostrar el icono de bandeja; la ventana se minimiza normalmente.");

            return false;
        }

        NativeMethods.ShowWindow(handle, NativeMethods.SW_HIDE);
        IsInNotificationArea = true;

        return true;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        tray.RestoreRequested -= OnRestoreRequested;

        if (sessionNotificationsRegistered)
        {
            NativeMethods.WTSUnRegisterSessionNotification(handle);
            sessionNotificationsRegistered = false;
        }

        subclass.Dispose();

        // The tray service belongs to the container, so it is hidden, not disposed.
        tray.Hide();
    }

    private void OnRestoreRequested(object? sender, EventArgs e) =>
        RestoreRequested?.Invoke(this, EventArgs.Empty);

    private bool OnMessage(uint message, IntPtr wParam, IntPtr lParam, out IntPtr result)
    {
        result = IntPtr.Zero;

        // A second instance asked us to come back instead of starting another copy.
        if (activationMessage != 0 && message == activationMessage)
        {
            RestoreRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (tray.HandleMessage(message, wParam, lParam))
        {
            return true;
        }

        switch (message)
        {
            case NativeMethods.WM_GETMINMAXINFO:
                ApplyMinimumSize(lParam);
                return false;

            // Minimising is left entirely to the system: the window goes to the
            // taskbar and the session stays open. Only the close button parks the
            // application in the notification area.
            case NativeMethods.WM_CLOSE when CloseToNotificationArea:
                var request = new WindowCloseRequest();
                CloseRequested?.Invoke(this, request);

                // Swallowed only if the handler actually took over. Otherwise the
                // close proceeds, rather than leaving a window that will not shut.
                return request.Handled;

            case NativeMethods.WM_WTSSESSION_CHANGE when wParam.ToInt32() == NativeMethods.WTS_SESSION_LOCK:
                SessionLocked?.Invoke(this, EventArgs.Empty);
                return false;

            default:
                return false;
        }
    }

    /// <summary>
    /// Keeps the window above the width where the adaptive layout stops making
    /// sense. The value arrives in effective pixels and is scaled for the display.
    /// </summary>
    private void ApplyMinimumSize(IntPtr lParam)
    {
        if (lParam == IntPtr.Zero)
        {
            return;
        }

        uint dpi = NativeMethods.GetDpiForWindow(handle);
        double scale = dpi == 0 ? 1d : dpi / BaselineDpi;

        var info = Marshal.PtrToStructure<NativeMethods.MinMaxInfo>(lParam);
        info.ptMinTrackSize.X = (int)Math.Round(minimumWidth * scale);
        info.ptMinTrackSize.Y = (int)Math.Round(minimumHeight * scale);
        Marshal.StructureToPtr(info, lParam, fDeleteOld: false);
    }
}

/// <summary>
/// Carries the outcome of a close button press back to the integration. Set
/// <see cref="Handled"/> when the application took over and the window must stay.
/// </summary>
internal sealed class WindowCloseRequest
{
    public bool Handled { get; set; }
}
