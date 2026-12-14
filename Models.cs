using System;

namespace AirportApp;

public class User
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Login { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Role { get; set; } = "Client"; 

    public bool IsAdmin => Role == "Admin";
    public string RoleDisplay => IsAdmin ? "Сотрудник аэропорта" : "Пассажир";
}

public class Flight
{
    public int Id { get; set; }
    public string FlightNumber { get; set; } = string.Empty;
    public string Airline { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public DateTime DepartureTime { get; set; }
    public string Status { get; set; } = "По расписанию"; 
    public decimal BasePrice { get; set; }
    public string AircraftModel { get; set; } = CabinLayout.DefaultAircraft;

    public int FreeSeats { get; set; }
    public int BookedSeats { get; set; }
    public int PaidSeats { get; set; }

    public string RouteDisplay => $"{Origin} ➔ {Destination}";
    public string DateDisplay => DepartureTime.ToString("dd.MM.yyyy HH:mm");
    public string PriceDisplay => $"{BasePrice:F0} BYN";
}

public class Seat
{
    public const string WindowPosition = "У окна";
    public const string AislePosition = "У прохода";
    public const string MiddlePosition = "Посередине";

    public int Id { get; set; }
    public int FlightId { get; set; }
    public string SeatNumber { get; set; } = string.Empty;
    public string SeatClass { get; set; } = "Эконом"; 
    public string Status { get; set; } = "Свободно"; 
    public decimal Price { get; set; }

    public int? BookingId { get; set; }
    public string? PassengerName { get; set; }
    public bool HasCancelRequest { get; set; }

    public bool IsFree => Status == "Свободно";
    public string PositionDisplay { get; internal set; } = "—";
    public string PriceDisplay => $"{Price:F0} BYN";
}

public class Booking
{
    public int Id { get; set; }
    public int SeatId { get; set; }
    public int UserId { get; set; }
    public string PassengerName { get; set; } = string.Empty;
    public string FlightNumber { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public DateTime DepartureTime { get; set; }
    public string SeatNumber { get; set; } = string.Empty;
    public string Status { get; set; } = "Ожидает оплаты";
    public decimal Price { get; set; }
    public bool HasCancelRequest { get; set; }
    public string BaggageInfo { get; set; } = string.Empty;
    public string BaggageStatus { get; set; } = "Не подтвержден";

    public string DateDisplay => DepartureTime.ToString("dd.MM.yyyy HH:mm");
    public string PriceDisplay => $"{Price:F0} BYN";
    public bool CanPay => Status == "Ожидает оплаты";
    public bool CanRequestCancel => (Status == "Ожидает оплаты" || Status == "Оплачена") && !HasCancelRequest;
    public string CancelStatusDisplay => HasCancelRequest ? "Запрошена отмена" : "—";
}

public class BaggageItem
{
    public int Id { get; set; }
    public int BookingId { get; set; }
    public string FlightNumber { get; set; } = string.Empty;
    public string PassengerName { get; set; } = string.Empty;
    public string SeatNumber { get; set; } = string.Empty;
    public string BaggageType { get; set; } = "Ручная кладь"; 
    public double WeightKg { get; set; }
    public decimal Price { get; set; }
    public bool IsConfirmed { get; set; }

    public string WeightDisplay => $"{WeightKg:F1} кг";
    public string PriceDisplay => $"{Price:F0} BYN";
    public string StatusDisplay => IsConfirmed ? "✓ Зарегистрирован" : "Ожидает на стойке";
}
