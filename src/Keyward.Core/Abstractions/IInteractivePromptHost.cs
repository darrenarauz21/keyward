namespace Keyward.Core.Abstractions;

/// <summary>
/// Lets a domain service ask the shell to come to the foreground before a system
/// dialog is raised. Windows places a prompt relative to the foreground window, so
/// without this the Windows Hello dialog can open behind the application.
/// </summary>
public interface IInteractivePromptHost
{
    void BringToForeground();
}

/// <summary>Default used by tests and by any host without a window.</summary>
public sealed class NullInteractivePromptHost : IInteractivePromptHost
{
    public void BringToForeground()
    {
        // Nothing to raise.
    }
}
