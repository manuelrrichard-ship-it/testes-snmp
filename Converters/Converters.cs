using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Converters;

internal static class PaletaDeCores
{
    public static Brush ObterPincel(string key) =>
        Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;

    public static Color ObterCor(string key) =>
        (ObterPincel(key) as SolidColorBrush)?.Color ?? Colors.Gray;
}

public sealed class ConversorDeSinalParaPincel : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        int rssi = value is int i ? i : -100;
        return PaletaDeCores.ObterPincel(rssi >= -60 ? "GoodBrush"
            : rssi >= -70 ? "AccentBrush"
            : rssi >= -80 ? "WarnBrush"
            : "BadBrush");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ConversorDeSeveridadeParaPincel : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        PaletaDeCores.ObterPincel(value is Severidade s
            ? s switch
            {
                Severidade.Critical => "BadBrush",
                Severidade.Warning => "WarnBrush",
                Severidade.Info => "InfoBrush",
                _ => "GoodBrush"
            }
            : "MuteBrush");

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class ConversorDePontuacaoParaPincel : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        int score = value is int i ? i : 0;
        return PaletaDeCores.ObterPincel(score >= 85 ? "GoodBrush"
            : score >= 65 ? "AccentBrush"
            : score >= 40 ? "WarnBrush"
            : "BadBrush");
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
