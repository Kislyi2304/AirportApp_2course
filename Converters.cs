using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AirportApp;

public class SeatStatusBrushConverter : IValueConverter
{
    public static readonly SeatStatusBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return (value?.ToString()) switch
        {
            "Свободно" => new SolidColorBrush(Color.Parse("#16a34a")),  
            "Забронировано" => new SolidColorBrush(Color.Parse("#d97706")), 
            "Оплачено" => new SolidColorBrush(Color.Parse("#dc2626")),    
            _ => new SolidColorBrush(Colors.Gray)
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotImplementedException();
}

public class BookingStatusBrushConverter : IValueConverter
{
    public static readonly BookingStatusBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return (value?.ToString()) switch
        {
            "Оплачена" => new SolidColorBrush(Color.Parse("#16a34a")),
            "Ожидает оплаты" => new SolidColorBrush(Color.Parse("#d97706")),
            "Отменена" => new SolidColorBrush(Color.Parse("#64748b")),
            _ => new SolidColorBrush(Colors.Gray)
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotImplementedException();
}
