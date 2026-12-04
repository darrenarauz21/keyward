using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace Keyward.App.Infrastructure;

/// <summary>
/// Sizes and centres a window.
///
/// <see cref="AppWindow.Resize"/> works in physical pixels while XAML lays out in
/// effective pixels, so a size taken straight from the design would come out too
/// small on any display above 100%: at 150% a 560 pixel window is only 373 effective
/// pixels wide and the content gets clipped. Every size here is therefore expressed
/// in effective pixels and scaled by the window's DPI.
/// </summary>
internal static class WindowSizing
{
    private const double BaselineDpi = 96d;

    /// <summary>Sizes the window in effective pixels and centres it on its display.</summary>
    internal static void Resize(Window window, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(window);

        IntPtr handle = WindowNative.GetWindowHandle(window);
        AppWindow appWindow = GetAppWindow(window);

        double scale = GetScaleFactor(handle);
        DisplayArea display = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest);
        RectInt32 workArea = display.WorkArea;

        // Never open larger than the usable desktop, so the window still fits on a
        // small laptop screen or a heavily scaled display.
        int scaledWidth = Math.Min((int)Math.Round(width * scale), workArea.Width);
        int scaledHeight = Math.Min((int)Math.Round(height * scale), workArea.Height);

        appWindow.Resize(new SizeInt32(scaledWidth, scaledHeight));

        appWindow.Move(new PointInt32(
            workArea.X + Math.Max((workArea.Width - scaledWidth) / 2, 0),
            workArea.Y + Math.Max((workArea.Height - scaledHeight) / 2, 0)));
    }

    /// <summary>Raises the window above every other application.</summary>
    internal static void BringToForeground(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        AppWindow appWindow = GetAppWindow(window);

        if (appWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        appWindow.Show();
        NativeMethods.SetForegroundWindow(WindowNative.GetWindowHandle(window));
    }

    internal static AppWindow GetAppWindow(Window window)
    {
        IntPtr handle = WindowNative.GetWindowHandle(window);
        WindowId id = Win32Interop.GetWindowIdFromWindow(handle);
        return AppWindow.GetFromWindowId(id);
    }

    private static double GetScaleFactor(IntPtr handle)
    {
        uint dpi = NativeMethods.GetDpiForWindow(handle);
        return dpi == 0 ? 1d : dpi / BaselineDpi;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern uint GetDpiForWindow(IntPtr hwnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(IntPtr hwnd);
    }
}
