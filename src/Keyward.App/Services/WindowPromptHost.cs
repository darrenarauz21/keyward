using Keyward.App.Infrastructure;
using Keyward.Core.Abstractions;
using Microsoft.UI.Xaml;

namespace Keyward.App.Services;

/// <summary>
/// Raises the active window before a system dialog is shown. Windows Hello places
/// its prompt over the foreground window, so without this the PIN dialog can appear
/// behind the application.
/// </summary>
public sealed class WindowPromptHost : IInteractivePromptHost
{
    public void BringToForeground()
    {
        if (Application.Current is App { ActiveWindow: { } window })
        {
            WindowSizing.BringToForeground(window);
        }
    }
}
