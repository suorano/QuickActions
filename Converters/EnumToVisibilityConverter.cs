using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace QuickActions.Converters;

/// <summary>
/// Visible when the bound enum value's name is in the (comma-separated) parameter,
/// otherwise Collapsed. Used to swap editor fields per ActionType / TerminalKind.
/// </summary>
public class EnumToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null || parameter is not string p) return Visibility.Collapsed;
        var current = value.ToString();
        foreach (var token in p.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (string.Equals(token, current, StringComparison.OrdinalIgnoreCase))
                return Visibility.Visible;
        return Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
