using Avalonia;
using Avalonia.Data.Converters;
using System.Globalization;

namespace DevTools.Daemon.Desktop;

public enum Tone { Default, Primary, Success, Warning, Danger }

public sealed record Indicator(string Text, Tone Tone);

public sealed class ToneThemeConverter : IValueConverter
{
    public static readonly ToneThemeConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Tone tone && Application.Current is { } app && app.TryGetResource($"Label{tone}.Small", app.ActualThemeVariant, out var theme) ? theme : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
