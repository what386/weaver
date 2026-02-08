using System;
using System.Globalization;
using System.Linq;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Weaver.Models;

namespace Weaver.Converters;

public class Base64ToImageConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string base64String || string.IsNullOrWhiteSpace(base64String))
            return null;

        try
        {
            var bytes = System.Convert.FromBase64String(base64String);
            using var stream = new System.IO.MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class HexToColorConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex))
            return new SolidColorBrush(Colors.White);

        try
        {
            // Remove # if present
            hex = hex.TrimStart('#');

            // Parse RGB values
            if (hex.Length == 6)
            {
                var r = System.Convert.ToByte(hex.Substring(0, 2), 16);
                var g = System.Convert.ToByte(hex.Substring(2, 2), 16);
                var b = System.Convert.ToByte(hex.Substring(4, 2), 16);
                return new SolidColorBrush(Color.FromRgb(r, g, b));
            }

            return new SolidColorBrush(Colors.White);
        }
        catch
        {
            return new SolidColorBrush(Colors.White);
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class TotalWeightConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is ThreeMFJob job)
            return job.Filaments.Sum(f => f.WeightGrams);

        if (value is Filament[] filaments)
            return filaments.Sum(f => f.WeightGrams);

        return 0.0;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class LogSeverityBrushConverter : IValueConverter
{
    private static readonly IBrush ErrorForeground = new SolidColorBrush(Color.Parse("#FFD13438"));
    private static readonly IBrush WarningForeground = new SolidColorBrush(Color.Parse("#FFE8A317"));
    private static readonly IBrush SuccessForeground = new SolidColorBrush(Color.Parse("#FF2EA043"));
    private static readonly IBrush InfoForeground = new SolidColorBrush(Color.Parse("#FF7F8A9A"));

    private static readonly IBrush ErrorBorder = new SolidColorBrush(Color.Parse("#66D13438"));
    private static readonly IBrush WarningBorder = new SolidColorBrush(Color.Parse("#66E8A317"));
    private static readonly IBrush SuccessBorder = new SolidColorBrush(Color.Parse("#662EA043"));
    private static readonly IBrush InfoBorder = new SolidColorBrush(Color.Parse("#664E5A6A"));

    private static readonly IBrush ErrorBackground = new SolidColorBrush(Color.Parse("#22D13438"));
    private static readonly IBrush WarningBackground = new SolidColorBrush(Color.Parse("#22E8A317"));
    private static readonly IBrush SuccessBackground = new SolidColorBrush(Color.Parse("#222EA043"));
    private static readonly IBrush InfoBackground = new SolidColorBrush(Color.Parse("#224E5A6A"));

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var message = value as string ?? string.Empty;
        var mode = parameter as string ?? "Foreground";
        var severity = ResolveSeverity(message);

        return mode switch
        {
            "Border" => severity switch
            {
                LogSeverity.Error => ErrorBorder,
                LogSeverity.Warning => WarningBorder,
                LogSeverity.Success => SuccessBorder,
                _ => InfoBorder,
            },
            "Background" => severity switch
            {
                LogSeverity.Error => ErrorBackground,
                LogSeverity.Warning => WarningBackground,
                LogSeverity.Success => SuccessBackground,
                _ => InfoBackground,
            },
            _ => severity switch
            {
                LogSeverity.Error => ErrorForeground,
                LogSeverity.Warning => WarningForeground,
                LogSeverity.Success => SuccessForeground,
                _ => InfoForeground,
            },
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }

    private static LogSeverity ResolveSeverity(string message)
    {
        var marker = message.IndexOf("] ", StringComparison.Ordinal);
        var payload = marker >= 0 && marker + 2 < message.Length
            ? message[(marker + 2)..]
            : message;

        if (payload.StartsWith("✗", StringComparison.Ordinal))
            return LogSeverity.Error;
        if (payload.StartsWith("⚠", StringComparison.Ordinal))
            return LogSeverity.Warning;
        if (payload.StartsWith("✓", StringComparison.Ordinal))
            return LogSeverity.Success;

        return LogSeverity.Info;
    }

    private enum LogSeverity
    {
        Info,
        Warning,
        Error,
        Success,
    }
}
