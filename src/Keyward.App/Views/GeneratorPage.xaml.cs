using Keyward.App.Infrastructure;
using Keyward.App.ViewModels;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Keyward.App.Views;

/// <summary>Standalone password and passphrase generator.</summary>
public sealed partial class GeneratorPage : Page
{
    public GeneratorPage()
    {
        ViewModel = AppHost.Resolve<GeneratorViewModel>();
        InitializeComponent();
    }

    public GeneratorViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync(CancellationToken.None);
    }
}
