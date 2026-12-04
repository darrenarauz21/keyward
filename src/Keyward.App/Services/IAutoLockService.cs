using Microsoft.UI.Dispatching;

namespace Keyward.App.Services;

/// <summary>Locks the vault after a period without user interaction.</summary>
public interface IAutoLockService
{
    event EventHandler? Timeout;

    /// <summary>Starts or restarts the countdown. A value of zero disables it.</summary>
    void Configure(int idleMinutes);

    void ReportActivity();

    void Suspend();
}

/// <inheritdoc />
public sealed class AutoLockService : IAutoLockService, IDisposable
{
    private DispatcherQueue? dispatcherQueue;
    private DispatcherQueueTimer? timer;
    private DateTimeOffset lastActivity = DateTimeOffset.UtcNow;
    private TimeSpan idleTimeout = TimeSpan.Zero;

    public event EventHandler? Timeout;

    public void Configure(int idleMinutes)
    {
        idleTimeout = idleMinutes <= 0 ? TimeSpan.Zero : TimeSpan.FromMinutes(idleMinutes);
        lastActivity = DateTimeOffset.UtcNow;

        Suspend();

        dispatcherQueue ??= DispatcherQueue.GetForCurrentThread();

        if (idleTimeout == TimeSpan.Zero || dispatcherQueue is null)
        {
            return;
        }

        timer = dispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(15);
        timer.Tick += OnTick;
        timer.Start();
    }

    public void ReportActivity() => lastActivity = DateTimeOffset.UtcNow;

    public void Suspend()
    {
        if (timer is null)
        {
            return;
        }

        timer.Stop();
        timer.Tick -= OnTick;
        timer = null;
    }

    public void Dispose() => Suspend();

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        if (idleTimeout == TimeSpan.Zero)
        {
            return;
        }

        if (DateTimeOffset.UtcNow - lastActivity >= idleTimeout)
        {
            Suspend();
            Timeout?.Invoke(this, EventArgs.Empty);
        }
    }
}
