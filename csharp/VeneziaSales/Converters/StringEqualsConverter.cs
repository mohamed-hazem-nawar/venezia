using System;
using System.Globalization;
using Avalonia.Data.Converters;

namespace VeneziaSales.Converters;

/// <summary>Returns true when the bound string equals the ConverterParameter.</summary>
public class StringEqualsConverter : IValueConverter
{
    public static readonly StringEqualsConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value?.ToString() == parameter?.ToString();

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
