using Keyward.App.Infrastructure;
using Keyward.App.Services;
using Keyward.Core.Models;
using Microsoft.UI;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;

namespace Keyward.App.Converters;

/// <summary>Colours the strength meter. Hue and label always travel together for accessibility.</summary>
public sealed partial class StrengthToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        PasswordStrengthLevel level = Resolve(value);

        Windows.UI.Color color = level switch
        {
            PasswordStrengthLevel.VeryWeak => Windows.UI.Color.FromArgb(255, 214, 68, 68),
            PasswordStrengthLevel.Weak => Windows.UI.Color.FromArgb(255, 224, 132, 51),
            PasswordStrengthLevel.Fair => Windows.UI.Color.FromArgb(255, 214, 183, 60),
            PasswordStrengthLevel.Strong => Windows.UI.Color.FromArgb(255, 86, 168, 106),
            PasswordStrengthLevel.VeryStrong => Windows.UI.Color.FromArgb(255, 45, 148, 122),
            _ => Colors.Gray,
        };

        return new SolidColorBrush(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();

    internal static PasswordStrengthLevel Resolve(object value) => value switch
    {
        PasswordStrengthResult result => result.Level,
        PasswordStrengthLevel level => level,
        _ => PasswordStrengthLevel.Empty,
    };
}

/// <summary>Resolves the localized label for a strength level.</summary>
public sealed partial class StrengthToLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        PasswordStrengthLevel level = StrengthToBrushConverter.Resolve(value);
        return AppHost.Resolve<ILocalizationService>().GetString($"Strength_{level}");
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>Converts a strength level to a 0-100 progress value.</summary>
public sealed partial class StrengthToPercentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        PasswordStrengthLevel level = StrengthToBrushConverter.Resolve(value);
        return (double)level / (double)PasswordStrengthLevel.VeryStrong * 100d;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}
