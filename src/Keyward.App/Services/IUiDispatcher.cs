using Microsoft.UI.Dispatching;

namespace Keyward.App.Services;

/// <summary>Marshals work onto the UI thread. Abstracted so view models stay testable.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

/// <inheritdoc />
public sealed class UiDispatcher : IUiDispatcher
{
    private DispatcherQueue? queue;

    /// <summary>Captures the queue of the thread that created the first window.</summary>
    public void Attach(DispatcherQueue dispatcherQueue) => queue = dispatcherQueue;

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (queue is null || queue.HasThreadAccess)
        {
            action();
            return;
        }

        queue.TryEnqueue(() => action());
    }
}
