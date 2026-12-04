using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.App.ViewModels;
using Keyward.Core.Abstractions;
using Keyward.Core.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Keyward.App.Views;

/// <summary>Main window hosting navigation and the content frame.</summary>
public sealed partial class ShellWindow : Window
{
    private const int WindowWidth = 1180;
    private const int WindowHeight = 760;

    /// <summary>Below this the adaptive layout has nothing left to give.</summary>
    private const int MinimumWidth = 480;
    private const int MinimumHeight = 480;

    private static readonly Dictionary<string, Type> PageMap = new(StringComparer.Ordinal)
    {
        ["vault"] = typeof(VaultPage),
        ["generator"] = typeof(GeneratorPage),
        ["health"] = typeof(HealthPage),
        ["share"] = typeof(SharePage),
        ["lan"] = typeof(LanPage),
        ["trash"] = typeof(TrashPage),
        ["settings"] = typeof(SettingsPage),
    };

    private readonly INavigationService navigation;
    private readonly IAutoLockService autoLock;
    private readonly TrayIconService tray;

    private ShellWindowIntegration? integration;
    private bool lockOnSessionLock = true;
    private bool exitRequested;

    public ShellWindow()
    {
        ViewModel = AppHost.Resolve<ShellViewModel>();

        InitializeComponent();

        // Window is not a FrameworkElement, so compiled bindings cannot be used at
        // this level. The root grid carries the view model for classic bindings.
        RootGrid.DataContext = ViewModel;

        navigation = AppHost.Resolve<INavigationService>();
        autoLock = AppHost.Resolve<IAutoLockService>();
        tray = AppHost.Resolve<TrayIconService>();

        Title = AppHost.Resolve<ILocalizationService>().GetString("App_Name");
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        AppHost.Resolve<IThemeService>().Register(RootGrid);
        AppHost.Resolve<IDialogService>().SetHost(RootGrid);

        navigation.SetFrame(ContentFrame);
        ViewModel.LockRequested += OnLockRequested;

        RootGrid.PointerMoved += OnUserActivity;
        RootGrid.KeyDown += OnUserKeyDown;

        WindowSizing.Resize(this, WindowWidth, WindowHeight);
        AttachShellIntegration();

        Closed += OnClosed;

        _ = UiFailureBoundary.GuardAsync("ShellWindow.Initialize", InitializeAsync);
    }

    public ShellViewModel ViewModel { get; }

    private void AttachShellIntegration()
    {
        integration = new ShellWindowIntegration(this, tray, MinimumWidth, MinimumHeight)
        {
            // Minimising is an ordinary minimise and keeps the vault open. Closing is
            // what ends the session and parks the application in the notification area.
            CloseToNotificationArea = true,
        };

        integration.SessionLocked += OnSessionLocked;
        integration.CloseRequested += OnCloseRequested;
        integration.RestoreRequested += OnRestoreRequested;

        tray.ExitRequested += OnTrayExitRequested;
    }

    private async Task InitializeAsync()
    {
        AppSettings settings = await AppHost.Resolve<IAppSettingsService>().LoadAsync();

        autoLock.Configure(settings.AutoLockMinutes);
        lockOnSessionLock = settings.LockOnSessionLock;

        NavigationRoot.SelectedItem = VaultNavItem;
        navigation.NavigateTo(typeof(VaultPage));

        await PurgeExpiredTrashAsync();
    }

    /// <summary>
    /// Closes out the retention window once per unlocked session. The trash promises
    /// entries are erased after <see cref="TrashPolicy.RetentionDays"/> days, and a
    /// promise that only holds while a particular screen is open is not a promise.
    /// A failure here must not block the vault, so it is recorded and swallowed.
    /// </summary>
    private static async Task PurgeExpiredTrashAsync()
    {
        try
        {
            int purged = await AppHost.Resolve<ICredentialService>().PurgeExpiredAsync();

            if (purged > 0)
            {
                DiagnosticsLog.Record("Trash", $"purgadas {purged} entradas caducadas");
            }
        }
        catch (Exception exception)
        {
            DiagnosticsLog.Record("Trash.Purge", exception);
        }
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag }
            && PageMap.TryGetValue(tag, out Type? pageType))
        {
            navigation.NavigateTo(pageType);
        }
    }

    private void OnUserActivity(object sender, PointerRoutedEventArgs e) => ViewModel.ReportActivity();

    private void OnUserKeyDown(object sender, KeyRoutedEventArgs e) => ViewModel.ReportActivity();

    /// <summary>The workstation was locked, so the vault follows if the user asked it to.</summary>
    private void OnSessionLocked(object? sender, EventArgs e)
    {
        if (lockOnSessionLock)
        {
            Lock("sesion de Windows bloqueada");
        }
    }

    /// <summary>
    /// The close button ends the vault session and leaves the application reachable
    /// from the notification area, rather than ending the process. Quitting for good
    /// is the Exit entry in the tray menu.
    /// </summary>
    private void OnCloseRequested(object? sender, WindowCloseRequest e)
    {
        // If the shell will not take the icon, closing for real beats parking the
        // window somewhere the user cannot reach it.
        if (integration?.MoveToNotificationArea() != true)
        {
            return;
        }

        // Deliberately not ViewModel.LockCommand: that swaps in the login window,
        // which would put a window back on screen we have just taken off it. The
        // login screen appears when the user comes back through the tray icon.
        DiagnosticsLog.Record("Lock", "ventana cerrada a la bandeja");

        AppHost.Resolve<IClipboardService>().ClearNow();
        autoLock.Suspend();
        AppHost.Resolve<IVaultService>().Lock();

        e.Handled = true;
    }

    /// <summary>
    /// Coming back from the notification area. The vault was locked on the way in, so
    /// this leads to the login window rather than a stale view of an open vault.
    /// </summary>
    private void OnRestoreRequested(object? sender, EventArgs e)
    {
        if (ViewModel.IsUnlocked)
        {
            integration?.Restore();
            return;
        }

        // Closing the shell for real from here, so the interception must stand down
        // or the swap below would be swallowed by it.
        if (integration is not null)
        {
            integration.CloseToNotificationArea = false;
        }

        ((App)Application.Current).ShowLoginWindow();
    }

    /// <summary>
    /// Single way out of the unlocked state. The reason is recorded because from the
    /// outside every lock looks the same: the session simply closed.
    /// </summary>
    private void Lock(string reason)
    {
        if (!ViewModel.LockCommand.CanExecute(null))
        {
            return;
        }

        DiagnosticsLog.Record("Lock", reason);
        ViewModel.LockCommand.Execute(null);
    }

    private void OnTrayExitRequested(object? sender, EventArgs e)
    {
        exitRequested = true;

        // Exit means exit: the close must not be turned back into a trip to the tray.
        if (integration is not null)
        {
            integration.CloseToNotificationArea = false;
        }

        Close();
    }

    private void OnLockRequested(object? sender, EventArgs e)
    {
        ViewModel.LockRequested -= OnLockRequested;

        // Locking from the tray leaves the window hidden; the login window replaces it.
        integration?.Restore();

        ((App)Application.Current).ShowLoginWindow();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        autoLock.Suspend();
        AppHost.Resolve<IClipboardService>().ClearNow();
        AppHost.Resolve<IVaultService>().Lock();

        tray.ExitRequested -= OnTrayExitRequested;

        if (integration is not null)
        {
            integration.SessionLocked -= OnSessionLocked;
            integration.CloseRequested -= OnCloseRequested;
            integration.RestoreRequested -= OnRestoreRequested;
            integration.Dispose();
            integration = null;
        }

        if (exitRequested)
        {
            Application.Current.Exit();
        }
    }
}
