using Microsoft.UI.Xaml;

namespace Keyward.App.Services;

/// <summary>Applies the requested colour theme to the application root.</summary>
public interface IThemeService
{
    ElementTheme CurrentTheme { get; }

    void Apply(string themeName);

    void Register(FrameworkElement root);
}

/// <inheritdoc />
public sealed class ThemeService : IThemeService
{
    private readonly List<WeakReference<FrameworkElement>> roots = [];

    public ElementTheme CurrentTheme { get; private set; } = ElementTheme.Default;

    public void Apply(string themeName)
    {
        CurrentTheme = themeName switch
        {
            "Light" => ElementTheme.Light,
            "Dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        foreach (WeakReference<FrameworkElement> reference in roots.ToArray())
        {
            if (reference.TryGetTarget(out FrameworkElement? root))
            {
                root.RequestedTheme = CurrentTheme;
            }
            else
            {
                roots.Remove(reference);
            }
        }
    }

    public void Register(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);

        roots.Add(new WeakReference<FrameworkElement>(root));
        root.RequestedTheme = CurrentTheme;
    }
}
