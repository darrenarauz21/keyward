using CommunityToolkit.Mvvm.ComponentModel;

namespace Keyward.App.ViewModels;

/// <summary>Shared state for view models that run asynchronous work.</summary>
public abstract partial class ObservableViewModel : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    protected void ClearStatus() => StatusMessage = string.Empty;
}
