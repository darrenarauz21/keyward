using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.Views;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Keyward.App;

/// <summary>
/// Application entry point. Responsibilities are limited to bootstrapping the
/// container, applying persisted preferences and switching between the login
/// window and the shell window.
/// </summary>
public partial class App : Application
{
    /// <summary>
    /// Identity the shell uses to group windows and to keep a pinned taskbar
    /// shortcut attached to this application. The installer stamps the same value on
    /// the Start menu shortcut; if the two disagree, pinning silently breaks.
    /// </summary>
    internal const string AppUserModelId = "Keyward.Vault";

    private static Mutex? instanceMutex;

    /// <summary>The window currently on screen. Used to anchor file pickers.</summary>
    internal Window? ActiveWindow { get; private set; }

    public App()
    {
        // Must run before any window exists for the shell to honour it.
        try
        {
            NativeMethods.SetCurrentProcessExplicitAppUserModelID(AppUserModelId);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            // Older shells simply group by executable path instead.
        }

        InitializeComponent();

        // Three separate paths can end the process, and before this every one of them
        // did it silently.
        UnhandledException += OnUnhandledException;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            DiagnosticsLog.Record("AppDomain", args.ExceptionObject as Exception);

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            DiagnosticsLog.Record("Task", args.Exception);
            args.SetObserved();
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // A second launch should surface the running instance, which may be sitting
        // in the notification area, rather than open a second vault window.
        if (!TryClaimSingleInstance())
        {
            Exit();
            return;
        }

        AppHost.Initialize();

        if (AppHost.Resolve<IUiDispatcher>() is UiDispatcher dispatcher)
        {
            dispatcher.Attach(DispatcherQueue.GetForCurrentThread());
        }

        ApplyStartupPreferences();
        ShowLoginWindow();
    }

    /// <summary>Replaces the login window with the main shell after a successful unlock.</summary>
    internal void ShowShellWindow()
    {
        var shell = new ShellWindow();
        SwapWindow(shell);
    }

    /// <summary>Returns to the login window when the vault is locked.</summary>
    internal void ShowLoginWindow()
    {
        var login = new LoginWindow();
        SwapWindow(login);
    }

    private void SwapWindow(Window next)
    {
        Window? previous = ActiveWindow;
        ActiveWindow = next;

        next.Activate();
        previous?.Close();
    }

    private static bool TryClaimSingleInstance()
    {
        instanceMutex = new Mutex(initiallyOwned: true, @"Local\Keyward.SingleInstance.v1", out bool created);

        if (created)
        {
            return true;
        }

        uint message = NativeMethods.RegisterWindowMessage(ShellWindowIntegration.ActivationMessageName);

        if (message != 0)
        {
            NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, message, IntPtr.Zero, IntPtr.Zero);
        }

        return false;
    }

    private static void ApplyStartupPreferences()
    {
        // Preferences live in the vault database but outside the encrypted payloads, so
        // they can be read before unlocking. The schema has to exist first: on a first
        // run the file is created here. Any failure falls back to the defaults rather
        // than blocking the login window.
        AppSettings settings;

        try
        {
            AppHost.Resolve<IDatabaseInitializer>().EnsureCreatedAsync().GetAwaiter().GetResult();
            settings = AppHost.Resolve<IAppSettingsService>().LoadAsync().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            settings = new AppSettings();
        }

        AppHost.Resolve<ILocalizationService>().SetLanguage(settings.Language);
        AppHost.Resolve<IThemeService>().Apply(settings.Theme);
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        DiagnosticsLog.Record("UI", e.Exception);

        // Never leave key material in memory after a crash path.
        try
        {
            AppHost.Resolve<IVaultService>().Lock();
        }
        catch (InvalidOperationException)
        {
            // The container was never initialised; nothing to lock.
        }
    }
}
