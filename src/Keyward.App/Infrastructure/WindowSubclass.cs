namespace Keyward.App.Infrastructure;

/// <summary>
/// Lets managed code see the window messages WinUI 3 does not surface: the tray
/// icon callback, session lock notifications and the minimum window size.
///
/// The delegate is held in a field because the subclass procedure is called from
/// unmanaged code; letting it be collected would tear down the process.
/// </summary>
internal sealed class WindowSubclass : IDisposable
{
    /// <summary>
    /// Returns true when the message was handled and <paramref name="result"/> should
    /// be returned instead of calling the default procedure.
    /// </summary>
    internal delegate bool MessageHandler(uint message, IntPtr wParam, IntPtr lParam, out IntPtr result);

    private static int nextId;

    private readonly NativeMethods.SubclassProc procedure;
    private readonly MessageHandler handler;
    private readonly IntPtr windowHandle;
    private readonly IntPtr subclassId;

    private bool disposed;

    internal WindowSubclass(IntPtr windowHandle, MessageHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        if (windowHandle == IntPtr.Zero)
        {
            throw new ArgumentException("A window handle is required.", nameof(windowHandle));
        }

        this.windowHandle = windowHandle;
        this.handler = handler;

        procedure = OnMessage;
        subclassId = new IntPtr(Interlocked.Increment(ref nextId));

        if (!NativeMethods.SetWindowSubclass(windowHandle, procedure, subclassId, IntPtr.Zero))
        {
            throw new InvalidOperationException("The window could not be subclassed.");
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        NativeMethods.RemoveWindowSubclass(windowHandle, procedure, subclassId);
    }

    private IntPtr OnMessage(
        IntPtr hWnd,
        uint message,
        IntPtr wParam,
        IntPtr lParam,
        IntPtr id,
        IntPtr referenceData)
    {
        if (message == NativeMethods.WM_DESTROY)
        {
            Dispose();
        }
        else if (!disposed && handler(message, wParam, lParam, out IntPtr result))
        {
            return result;
        }

        return NativeMethods.DefSubclassProc(hWnd, message, wParam, lParam);
    }
}
