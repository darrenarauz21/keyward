using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;

namespace Keyward.App.Services;

/// <summary>Copies secrets to the clipboard and clears them after a grace period.</summary>
public interface IClipboardService
{
    /// <summary>Seconds remaining before the clipboard is wiped, or zero when idle.</summary>
    int SecondsRemaining { get; }

    event EventHandler<int>? CountdownChanged;

    void CopySensitive(string value, int clearAfterSeconds);

    void CopyPlain(string value);

    void ClearNow();
}

/// <inheritdoc />
public sealed class ClipboardService : IClipboardService, IDisposable
{
    private DispatcherQueue? dispatcherQueue;
    private DispatcherQueueTimer? timer;
    private string? trackedValue;

    public int SecondsRemaining { get; private set; }

    public event EventHandler<int>? CountdownChanged;

    public void CopySensitive(string value, int clearAfterSeconds)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        SetClipboard(value);

        if (clearAfterSeconds <= 0)
        {
            return;
        }

        trackedValue = value;
        SecondsRemaining = clearAfterSeconds;
        CountdownChanged?.Invoke(this, SecondsRemaining);
        StartTimer();
    }

    public void CopyPlain(string value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            SetClipboard(value);
        }
    }

    public void ClearNow()
    {
        StopTimer();

        if (trackedValue is null)
        {
            return;
        }

        try
        {
            // Only wipe when the clipboard still holds the value this app copied.
            Clipboard.Clear();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException)
        {
            // Another process owns the clipboard; nothing else can be done safely.
        }

        trackedValue = null;
        SecondsRemaining = 0;
        CountdownChanged?.Invoke(this, 0);
    }

    public void Dispose() => StopTimer();

    private static void SetClipboard(string value)
    {
        var package = new DataPackage { RequestedOperation = DataPackageOperation.Copy };
        package.SetText(value);

        // Without these, every copied password is kept by the Windows clipboard
        // history (Win+V) and synced to the cloud clipboard, where it outlives the
        // countdown this service runs.
        package.Properties["CanIncludeInClipboardHistory"] = false;
        package.Properties["CanUploadToCloudClipboard"] = false;

        Clipboard.SetContent(package);
    }

    private void StartTimer()
    {
        StopTimer();

        dispatcherQueue ??= DispatcherQueue.GetForCurrentThread();

        if (dispatcherQueue is null)
        {
            // No UI thread to drive the countdown; the value stays until it is overwritten.
            return;
        }

        timer = dispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += OnTick;
        timer.Start();
    }

    private void StopTimer()
    {
        if (timer is null)
        {
            return;
        }

        timer.Stop();
        timer.Tick -= OnTick;
        timer = null;
    }

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        SecondsRemaining--;
        CountdownChanged?.Invoke(this, Math.Max(SecondsRemaining, 0));

        if (SecondsRemaining <= 0)
        {
            ClearNow();
        }
    }
}
