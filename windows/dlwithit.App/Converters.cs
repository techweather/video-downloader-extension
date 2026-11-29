using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;

namespace Dlwithit.App;

/// <summary>true → Visible. ConverterParameter="Invert" flips it.</summary>
public sealed class BoolToVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        var on = value is true;
        if (parameter as string == "Invert") on = !on;
        return on ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        value is Visibility.Visible;
}

/// <summary>Non-null (and non-empty text) → Visible.</summary>
public sealed class NullToVisibility : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language) =>
        value is null || value is string { Length: 0 } ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, string language) =>
        throw new NotSupportedException();
}

/// <summary>Helpers for x:Bind function bindings.</summary>
public static class Show
{
    public static Visibility If(bool value) => value ? Visibility.Visible : Visibility.Collapsed;
    public static Visibility IfNot(bool value) => value ? Visibility.Collapsed : Visibility.Visible;
    public static Visibility IfText(string? value) => string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Red for a failed or missing item's detail line, else the secondary text colour.</summary>
    public static Brush DetailBrush(bool error) =>
        (Brush)Application.Current.Resources[error ? "SystemFillColorCriticalBrush" : "TextFillColorSecondaryBrush"];
}
