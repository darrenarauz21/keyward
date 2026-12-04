using Keyward.App.Services;
using Microsoft.UI.Xaml.Markup;

namespace Keyward.App.Infrastructure;

/// <summary>
/// XAML markup extension used as <c>{infra:Localize Key=Login_Title}</c>.
/// Routing every literal through it keeps the views free of hard coded text.
/// </summary>
[MarkupExtensionReturnType(ReturnType = typeof(string))]
public sealed partial class LocalizeExtension : MarkupExtension
{
    /// <summary>Resource key defined in <c>Resources.resw</c>.</summary>
    public string Key { get; set; } = string.Empty;

    protected override object ProvideValue()
    {
        ILocalizationService localization = AppHost.Resolve<ILocalizationService>();
        return localization.GetString(Key);
    }
}
