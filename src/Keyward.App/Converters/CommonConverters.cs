using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;

namespace Keyward.App.Converters;

/// <summary>Maps <c>true</c> to <see cref="Visibility.Visible"/>.</summary>
public sealed partial class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is Visibility.Visible;
}

/// <summary>Maps <c>false</c> to <see cref="Visibility.Visible"/>.</summary>
public sealed partial class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is not Visibility.Visible;
}

/// <summary>Negates a boolean.</summary>
public sealed partial class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is not true;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is not true;
}

/// <summary>Shows an element only when the bound string has content.</summary>
public sealed partial class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>Reports whether the bound string has content. Used to open notification bars.</summary>
public sealed partial class StringToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        !string.IsNullOrWhiteSpace(value as string);

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>Formats a timestamp as a short, culture aware relative description.</summary>
public sealed partial class RelativeDateConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is not DateTimeOffset timestamp)
        {
            return string.Empty;
        }

        TimeSpan elapsed = DateTimeOffset.UtcNow - timestamp;
        ILocalizationService localization = AppHost.Resolve<ILocalizationService>();

        return elapsed switch
        {
            { TotalMinutes: < 1 } => localization.GetString("Time_JustNow"),
            { TotalHours: < 1 } => localization.GetString("Time_Minutes", (int)elapsed.TotalMinutes),
            { TotalDays: < 1 } => localization.GetString("Time_Hours", (int)elapsed.TotalHours),
            { TotalDays: < 30 } => localization.GetString("Time_Days", (int)elapsed.TotalDays),
            _ => timestamp.ToLocalTime().ToString("d", localization.CurrentCulture),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>
/// Colours the trash countdown. Amber on the last days is a nudge, not an alarm:
/// nothing is lost yet, and the entry is still one click from coming back.
/// </summary>
public sealed partial class ExpiryToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true
            ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 224, 132, 51))
            : Application.Current.Resources["TextFillColorTertiaryBrush"];

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>
/// Colours a contact's verification status. The wording carries the meaning; this
/// only reinforces it, so an unverified contact still reads as unverified in a
/// screenshot or to someone who cannot tell the two hues apart.
/// </summary>
public sealed partial class VerifiedToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is true
            ? Application.Current.Resources["TextFillColorSecondaryBrush"]
            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 224, 132, 51));

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
