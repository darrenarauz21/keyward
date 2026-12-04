using Keyward.App.Infrastructure;
using Keyward.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Keyward.App.Views;

/// <summary>Audit of weak, reused, missing and stale passwords.</summary>
public sealed partial class HealthPage : Page
{
    public HealthPage()
    {
        ViewModel = AppHost.Resolve<HealthViewModel>();
        InitializeComponent();
    }

    public HealthViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync(CancellationToken.None);
    }
}
