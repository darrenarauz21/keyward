using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace Keyward.App.Services;

/// <summary>Drives the frame inside the shell window.</summary>
public interface INavigationService
{
    event EventHandler<Type>? Navigated;

    bool CanGoBack { get; }

    void SetFrame(Frame frame);

    void NavigateTo(Type pageType, object? parameter = null);

    void GoBack();
}

/// <inheritdoc />
public sealed class NavigationService : INavigationService
{
    private Frame? frame;

    public event EventHandler<Type>? Navigated;

    public bool CanGoBack => frame?.CanGoBack ?? false;

    public void SetFrame(Frame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);

        if (this.frame is not null)
        {
            this.frame.Navigated -= OnNavigated;
        }

        this.frame = frame;
        this.frame.Navigated += OnNavigated;
    }

    public void NavigateTo(Type pageType, object? parameter = null)
    {
        ArgumentNullException.ThrowIfNull(pageType);

        if (frame is null || frame.CurrentSourcePageType == pageType)
        {
            return;
        }

        frame.Navigate(pageType, parameter, new DrillInNavigationTransitionInfo());
    }

    public void GoBack()
    {
        if (frame?.CanGoBack == true)
        {
            frame.GoBack();
        }
    }

    private void OnNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e) =>
        Navigated?.Invoke(this, e.SourcePageType);
}
