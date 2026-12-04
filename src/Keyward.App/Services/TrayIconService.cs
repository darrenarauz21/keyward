using System.Runtime.InteropServices;
using Keyward.App.Infrastructure;

namespace Keyward.App.Services;

/// <summary>
/// Shell_NotifyIcon based tray icon. The icon is taken from the executable, so it
/// always matches the one the installer and the taskbar use.
/// </summary>
public sealed class TrayIconService(ILocalizationService localization) : ITrayIconService, IDisposable
{
    /// <summary>Callback message the shell posts for this icon.</summary>
    internal const uint TrayCallbackMessage = NativeMethods.WM_APP + 1;

    private const uint IconId = 1;

    private const uint CommandOpen = 1;
    private const uint CommandExit = 3;

    private readonly ILocalizationService localization = localization;

    private IntPtr windowHandle;
    private IntPtr iconHandle;
    private bool disposed;

    public bool IsVisible { get; private set; }

    public event EventHandler? RestoreRequested;

    public event EventHandler? ExitRequested;

    public void Attach(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            throw new ArgumentException("A window handle is required.", nameof(handle));
        }

        windowHandle = handle;
    }

    /// <summary>Handles the shell callback. Returns true when the message was consumed.</summary>
    internal bool HandleMessage(uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message != TrayCallbackMessage)
        {
            return false;
        }

        // With NOTIFYICON_VERSION_4 the event lives in the low word of lParam.
        uint notification = (uint)(lParam.ToInt64() & 0xFFFF);

        switch (notification)
        {
            case NativeMethods.WM_LBUTTONUP:
            case NativeMethods.WM_LBUTTONDBLCLK:
                RestoreRequested?.Invoke(this, EventArgs.Empty);
                return true;

            case NativeMethods.WM_RBUTTONUP:
                ShowContextMenu();
                return true;

            default:
                return false;
        }
    }

    public bool Show()
    {
        if (IsVisible)
        {
            return true;
        }

        if (windowHandle == IntPtr.Zero)
        {
            DiagnosticsLog.Record("Tray", "Sin ventana asociada.");
            return false;
        }

        iconHandle = LoadApplicationIcon();

        NativeMethods.NotifyIconData data = CreateData();

        // Asking for an icon we do not have makes the shell reject the whole request.
        data.uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_TIP | NativeMethods.NIF_SHOWTIP;

        if (iconHandle != IntPtr.Zero)
        {
            data.uFlags |= NativeMethods.NIF_ICON;
            data.hIcon = iconHandle;
        }

        data.uCallbackMessage = TrayCallbackMessage;
        data.szTip = localization.GetString("App_Name");

        if (!NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref data))
        {
            DiagnosticsLog.Record(
                "Tray",
                $"Shell_NotifyIcon(NIM_ADD) fallo. Error {Marshal.GetLastWin32Error()}.");

            ReleaseIcon();
            return false;
        }

        NativeMethods.NotifyIconData version = CreateData();
        version.uVersion = NativeMethods.NOTIFYICON_VERSION_4;
        NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_SETVERSION, ref version);

        IsVisible = true;
        return true;
    }

    public void Hide()
    {
        if (!IsVisible)
        {
            return;
        }

        NativeMethods.NotifyIconData data = CreateData();
        NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref data);

        ReleaseIcon();
        IsVisible = false;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Hide();
    }

    private bool HandleCommand(uint command)
    {
        switch (command)
        {
            case CommandOpen:
                RestoreRequested?.Invoke(this, EventArgs.Empty);
                return true;

            case CommandExit:
                ExitRequested?.Invoke(this, EventArgs.Empty);
                return true;

            default:
                return false;
        }
    }

    private void ShowContextMenu()
    {
        IntPtr menu = NativeMethods.CreatePopupMenu();

        if (menu == IntPtr.Zero)
        {
            return;
        }

        try
        {
            NativeMethods.AppendMenu(
                menu, NativeMethods.MF_STRING, new UIntPtr(CommandOpen),
                localization.GetString("Tray_Open"));
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, UIntPtr.Zero, null);
            NativeMethods.AppendMenu(
                menu, NativeMethods.MF_STRING, new UIntPtr(CommandExit),
                localization.GetString("Tray_Exit"));

            if (!NativeMethods.GetCursorPos(out NativeMethods.Point cursor))
            {
                return;
            }

            // Documented requirement: the owner window must be in the foreground or
            // the menu will not dismiss when the user clicks elsewhere.
            NativeMethods.SetForegroundWindow(windowHandle);

            int command = NativeMethods.TrackPopupMenuEx(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD,
                cursor.X,
                cursor.Y,
                windowHandle,
                IntPtr.Zero);

            NativeMethods.PostMessage(windowHandle, NativeMethods.WM_NULL, IntPtr.Zero, IntPtr.Zero);

            if (command > 0)
            {
                HandleCommand((uint)command);
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    private NativeMethods.NotifyIconData CreateData() => new()
    {
        cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.NotifyIconData>(),
        hWnd = windowHandle,
        uID = IconId,
        szTip = string.Empty,
        szInfo = string.Empty,
        szInfoTitle = string.Empty,
    };

    private static IntPtr LoadApplicationIcon()
    {
        string? executable = Environment.ProcessPath;

        if (string.IsNullOrEmpty(executable))
        {
            return IntPtr.Zero;
        }

        // The small icon is the one the notification area draws.
        NativeMethods.ExtractIconEx(executable, 0, out IntPtr large, out IntPtr small, 1);

        if (large != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(large);
        }

        return small;
    }

    private void ReleaseIcon()
    {
        if (iconHandle != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(iconHandle);
            iconHandle = IntPtr.Zero;
        }
    }
}
