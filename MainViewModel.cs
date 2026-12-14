using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AirportApp;

public partial class MainViewModel : ObservableObject
{
    private const string DefaultRegisterRole = "Клиент";

    //авторизация регистрация
    [ObservableProperty] private string _loginText = string.Empty;
    [ObservableProperty] private string _passwordText = string.Empty;
    [ObservableProperty] private string _fullNameText = string.Empty;
    [ObservableProperty] private bool _isRegisterMode;
    [ObservableProperty] private string _registerRole = DefaultRegisterRole;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _hasError;

    [ObservableProperty] private User? _currentUser;
    [ObservableProperty] private bool _isLoggedIn;
    [ObservableProperty] private bool _isAdmin;
    [ObservableProperty] private bool _isClient;

    public string SwitchAuthButtonText => IsRegisterMode ? "Уже есть аккаунт? Войти" : "Нет аккаунта? Зарегистрироваться";
    public string AuthTitle => IsRegisterMode ? "Регистрация нового пользователя" : "Вход в систему";

    public ObservableCollection<string> RegisterRoles { get; } = new() { DefaultRegisterRole, "Сотрудник" };

    //модуль админа
    [ObservableProperty] private ObservableCollection<Flight> _adminFlights = new();
    [NotifyPropertyChangedFor(nameof(CanChooseAdminSeat))]
    [ObservableProperty] private Flight? _selectedAdminFlight;
    [ObservableProperty] private ObservableCollection<Seat> _adminSeats = new();
    [ObservableProperty] private Seat? _selectedAdminSeat;
    [ObservableProperty] private string _adminSearchText = string.Empty;
    [ObservableProperty] private string _adminSeatFilter = "Все";
    public bool CanChooseAdminSeat => SelectedAdminFlight != null;
    
    [NotifyPropertyChangedFor(nameof(IsNewFlight))]
    [ObservableProperty] private int _formFlightId;
    [ObservableProperty] private string _formFlightNumber = "B2-555";
    [ObservableProperty] private string _formAirline = "Belavia";
    [ObservableProperty] private string _formOrigin = "Минск";
    [ObservableProperty] private string _formDestination = "Сочи";
    [ObservableProperty] private string _formDepartureDate = DateTime.Today.AddDays(2).ToString("dd.MM.yyyy");
    [ObservableProperty] private string _formDepartureTime = "12:00";
    [ObservableProperty] private string _formPriceText = "310";
    [ObservableProperty] private string _formStatus = "По расписанию";
    [ObservableProperty] private string _formAircraft = CabinLayout.DefaultAircraft;
    [ObservableProperty] private string _adminStatusMessage = string.Empty;

    public bool IsNewFlight => FormFlightId == 0;
    public System.Collections.Generic.IReadOnlyList<string> AircraftOptions => CabinLayout.AircraftModels;

    public ObservableCollection<string> StatusOptions { get; } = new()
    {
        "По расписанию", "Идет посадка", "Вылетел", "Отменен"
    };

    public ObservableCollection<string> SeatFilterOptions { get; } = new()
    {
        "Все", "Свободно", "Забронировано", "Оплачено"
    };

    // Стойка регистрации (багаж)
    [ObservableProperty] private ObservableCollection<BaggageItem> _baggageList = new();
    [ObservableProperty] private BaggageItem? _selectedBaggage;
    [ObservableProperty] private string _baggageSearchText = string.Empty;
    [ObservableProperty] private string _actualWeightText = string.Empty;

    //модуль пользователя
    [ObservableProperty] private ObservableCollection<Flight> _clientFlights = new();
    [NotifyPropertyChangedFor(nameof(CanChooseClientSeat))]
    [ObservableProperty] private Flight? _selectedClientFlight;
    [NotifyPropertyChangedFor(nameof(ClientSeatSummary))]
    [NotifyPropertyChangedFor(nameof(CanBookClientSeat))]
    [ObservableProperty] private Seat? _selectedClientSeat;
    [ObservableProperty] private string _clientSearchText = string.Empty;

    public bool CanChooseClientSeat => SelectedClientFlight != null;
    public bool CanBookClientSeat => SelectedClientSeat is { IsFree: true };
    public string ClientSeatSummary => SelectedClientSeat is { } seat
        ? $"Место {seat.SeatNumber} · {seat.SeatClass} · {seat.PriceDisplay}"
        : "Место не выбрано";

    // оформление билета и выбор багажа
    [ObservableProperty] private string _selectedBaggageType = "Ручная кладь (до 10 кг — бесплатно)";
    [ObservableProperty] private string _baggageWeightText = "8,0";
    [ObservableProperty] private decimal _baggagePrice = 0m;
    [ObservableProperty] private decimal _totalPrice = 0m;
    [ObservableProperty] private bool _payNow = true;
    [NotifyPropertyChangedFor(nameof(HasClientStatusMessage))]
    [ObservableProperty] private string _clientStatusMessage = string.Empty;

    public bool HasClientStatusMessage => !string.IsNullOrEmpty(ClientStatusMessage);

    public ObservableCollection<string> BaggageTypes { get; } = new()
    {
        "Ручная кладь (до 10 кг — бесплатно)",
        "Чемодан (до 23 кг — 40 BYN)",
        "Животное в салоне/отсеке (150 BYN)"
    };

    // Мои билеты
    [ObservableProperty] private ObservableCollection<Booking> _myBookings = new();
    [ObservableProperty] private Booking? _selectedBooking;

    public MainViewModel()
    {
        Database.Initialize();
    }
    
    [RelayCommand]
    private void ToggleAuthMode()
    {
        IsRegisterMode = !IsRegisterMode;
        LoginText = string.Empty;
        PasswordText = string.Empty;
        FullNameText = string.Empty;
        RegisterRole = DefaultRegisterRole;
        ErrorMessage = string.Empty;
        HasError = false;
        OnPropertyChanged(nameof(SwitchAuthButtonText));
        OnPropertyChanged(nameof(AuthTitle));
    }

    [RelayCommand]
    private void Login()
    {
        ErrorMessage = string.Empty;
        HasError = false;

        var user = Database.Login(LoginText, PasswordText);
        if (user != null)
        {
            CurrentUser = user;
            IsLoggedIn = true;
            IsAdmin = user.IsAdmin;
            IsClient = !user.IsAdmin;

            if (IsAdmin)
                LoadAdminData();
            else
                LoadClientData();
        }
        else
        {
            ErrorMessage = "Неверный логин или пароль.";
            HasError = true;
        }
    }

    [RelayCommand]
    private void Register()
    {
        ErrorMessage = string.Empty;
        HasError = false;

        var role = RegisterRole == "Сотрудник" ? "Admin" : "Client";
        if (Database.Register(FullNameText, LoginText, PasswordText, role, out var error))
        {
            IsRegisterMode = false;
            OnPropertyChanged(nameof(SwitchAuthButtonText));
            OnPropertyChanged(nameof(AuthTitle));
            Login();
        }
        else
        {
            ErrorMessage = error;
            HasError = true;
        }
    }

    [RelayCommand]
    private void Logout()
    {
        CurrentUser = null;
        IsLoggedIn = false;
        IsAdmin = false;
        IsClient = false;
        SelectedClientFlight = null;
        ClientStatusMessage = string.Empty;
        LoginText = string.Empty;
        PasswordText = string.Empty;
        ErrorMessage = string.Empty;
        HasError = false;
    }

    //логика админа
    public void LoadAdminData()
    {
        LoadAdminFlights();
        LoadBaggage();
    }

    public void LoadAdminFlights()
    {
        var selectedId = SelectedAdminFlight?.Id;
        var flights = Database.GetFlights(AdminSearchText);
        AdminFlights.Clear();
        foreach (var f in flights) AdminFlights.Add(f);

        SelectedAdminFlight = AdminFlights.FirstOrDefault(f => f.Id == selectedId)
            ?? AdminFlights.FirstOrDefault();
    }

    partial void OnSelectedAdminFlightChanged(Flight? value)
    {
        if (value != null)
        {
            FormFlightId = value.Id;
            FormFlightNumber = value.FlightNumber;
            FormAirline = value.Airline;
            FormOrigin = value.Origin;
            FormDestination = value.Destination;
            FormDepartureDate = value.DepartureTime.ToString("dd.MM.yyyy");
            FormDepartureTime = value.DepartureTime.ToString("HH:mm");
            FormPriceText = value.BasePrice.ToString("F0");
            FormStatus = value.Status;
            FormAircraft = value.AircraftModel;
        }
        LoadAdminSeats();
    }

    partial void OnAdminSeatFilterChanged(string value) => LoadAdminSeats();

    public void LoadAdminSeats()
    {
        AdminSeats.Clear();
        SelectedAdminSeat = null;
        if (SelectedAdminFlight == null) return;

        var seats = Database.GetSeats(SelectedAdminFlight.Id, AdminSeatFilter);
        foreach (var s in seats) AdminSeats.Add(s);
    }

    public void SelectAdminSeat(Seat seat)
    {
        if (AdminSeatFilter != "Все" && AdminSeatFilter != seat.Status)
            AdminSeatFilter = "Все";
        else
            LoadAdminSeats();

        SelectedAdminSeat = AdminSeats.FirstOrDefault(item => item.Id == seat.Id);
    }

    partial void OnAdminSearchTextChanged(string value) => LoadAdminFlights();

    [RelayCommand]
    private void ResetAdminSearch()
    {
        AdminSearchText = string.Empty;
        AdminSeatFilter = "Все";
    }

    [RelayCommand]
    private void NewFlightForm()
    {
        FormFlightId = 0;
        FormFlightNumber = "B2-" + new Random().Next(100, 999);
        FormAirline = "Belavia";
        FormOrigin = "Минск";
        FormDestination = string.Empty;
        FormDepartureDate = DateTime.Today.AddDays(2).ToString("dd.MM.yyyy");
        FormDepartureTime = "12:00";
        FormPriceText = "300";
        FormStatus = "По расписанию";
        FormAircraft = CabinLayout.DefaultAircraft;
        AdminStatusMessage = "Заполните форму и нажмите «Сохранить» для добавления рейса.";
    }

    [RelayCommand]
    private void SaveFlight()
    {
        if (IsNewFlight && !AircraftOptions.Contains(FormAircraft))
        {
            AdminStatusMessage = "Выберите модель самолёта.";
            return;
        }

        if (string.IsNullOrWhiteSpace(FormFlightNumber) || string.IsNullOrWhiteSpace(FormDestination))
        {
            AdminStatusMessage = "Укажите номер рейса и пункт назначения.";
            return;
        }

        if (!decimal.TryParse(FormPriceText.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var price) || price <= 0)
        {
            AdminStatusMessage = "Введите корректную цену билета.";
            return;
        }

        DateTime depDate;
        if (!DateTime.TryParseExact(FormDepartureDate.Trim(), new[] { "dd.MM.yyyy", "yyyy-MM-dd", "d.M.yyyy" },
            CultureInfo.InvariantCulture, DateTimeStyles.None, out depDate))
        {
            if (!DateTime.TryParse(FormDepartureDate, out depDate))
            {
                AdminStatusMessage = "Некорректная дата вылета (формат: дд.мм.гггг, например 15.11.2026).";
                return;
            }
        }

        TimeSpan depTime;
        if (!TimeSpan.TryParse(FormDepartureTime.Trim(), out depTime))
        {
            depTime = new TimeSpan(12, 0, 0);
        }

        var dep = depDate.Date + depTime;

        var flight = new Flight
        {
            Id = FormFlightId,
            FlightNumber = FormFlightNumber.Trim().ToUpperInvariant(),
            Airline = FormAirline.Trim(),
            Origin = FormOrigin.Trim(),
            Destination = FormDestination.Trim(),
            DepartureTime = dep,
            Status = FormStatus,
            BasePrice = price,
            AircraftModel = FormAircraft
        };

        if (FormFlightId == 0)
        {
            Database.AddFlight(flight);
            AdminStatusMessage = $"Рейс {flight.FlightNumber} успешно добавлен!";
        }
        else
        {
            Database.UpdateFlight(flight);
            AdminStatusMessage = $"Рейс {flight.FlightNumber} обновлен.";
        }

        LoadAdminFlights();
    }

    [RelayCommand]
    private void DeleteFlight()
    {
        if (SelectedAdminFlight == null) return;
        Database.DeleteFlight(SelectedAdminFlight.Id);
        AdminStatusMessage = $"Рейс {SelectedAdminFlight.FlightNumber} удален.";
        SelectedAdminFlight = null;
        LoadAdminFlights();
    }

    [RelayCommand]
    private void AdminCancelSeatBooking()
    {
        if (SelectedAdminSeat == null || !SelectedAdminSeat.BookingId.HasValue)
        {
            AdminStatusMessage = "Выберите занятое место с активной бронью.";
            return;
        }

        Database.AdminCancelBooking(SelectedAdminSeat.BookingId.Value);
        AdminStatusMessage = $"Бронь места {SelectedAdminSeat.SeatNumber} отменена, место освобождено.";
        LoadAdminSeats();
        LoadAdminFlights();
    }

    // Стойка регистрации
    public void LoadBaggage()
    {
        BaggageList.Clear();
        var items = Database.GetBaggageList(BaggageSearchText);
        foreach (var b in items) BaggageList.Add(b);
        SelectedBaggage = null;
        ActualWeightText = string.Empty;
    }

    partial void OnSelectedBaggageChanged(BaggageItem? value)
    {
        ActualWeightText = value != null ? value.WeightKg.ToString("F1") : string.Empty;
    }

    partial void OnBaggageSearchTextChanged(string value) => LoadBaggage();

    [RelayCommand]
    private void ConfirmBaggageAtDesk()
    {
        if (SelectedBaggage == null) return;

        double? verified = null;
        if (double.TryParse(ActualWeightText.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var w) && w > 0)
            verified = w;

        Database.ConfirmBaggage(SelectedBaggage.Id, verified);
        AdminStatusMessage = $"Багаж пассажира {SelectedBaggage.PassengerName} подтвержден на стойке!";
        LoadBaggage();
    }

    //логика пользователя
    public void LoadClientData()
    {
        LoadClientFlights();
        LoadMyBookings();
    }

    public void LoadClientFlights()
    {
        var selectedId = SelectedClientFlight?.Id;
        var selectedSeat = SelectedClientSeat;
        var flights = Database.GetFlights(ClientSearchText);
        ClientFlights.Clear();
        foreach (var f in flights) ClientFlights.Add(f);

        SelectedClientFlight = ClientFlights.FirstOrDefault(f => f.Id == selectedId);
        if (selectedSeat != null && SelectedClientFlight?.Id == selectedSeat.FlightId)
            SelectedClientSeat = Database.GetSeats(selectedSeat.FlightId)
                .FirstOrDefault(seat => seat.Id == selectedSeat.Id && seat.IsFree);
    }

    partial void OnSelectedClientFlightChanged(Flight? value)
    {
        SelectedClientSeat = null;
        RecalculateClientPrice();
    }

    partial void OnSelectedClientSeatChanged(Seat? value) => RecalculateClientPrice();
    partial void OnSelectedBaggageTypeChanged(string value)
    {
        if (value.StartsWith("Ручная")) BaggageWeightText = "8,0";
        else if (value.StartsWith("Чемодан")) BaggageWeightText = "20,0";
        else if (value.StartsWith("Животное")) BaggageWeightText = "5,0";
        RecalculateClientPrice();
    }
    partial void OnBaggageWeightTextChanged(string value) => RecalculateClientPrice();

    private void RecalculateClientPrice()
    {
        decimal seatPrice = SelectedClientSeat?.Price ?? (SelectedClientFlight?.BasePrice ?? 0);

        double w = 0;
        double.TryParse(BaggageWeightText.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out w);

        decimal bPrice = 0;
        if (SelectedBaggageType.StartsWith("Ручная"))
            bPrice = w <= 10.0 ? 0m : 20m;
        else if (SelectedBaggageType.StartsWith("Чемодан"))
            bPrice = w <= 23.0 ? 40m : 40m + (decimal)Math.Ceiling(w - 23.0) * 10m;
        else if (SelectedBaggageType.StartsWith("Животное"))
            bPrice = 150m;

        BaggagePrice = bPrice;
        TotalPrice = seatPrice + bPrice;
    }

    partial void OnClientSearchTextChanged(string value) => LoadClientFlights();

    [RelayCommand]
    private void BookSeat()
    {
        if (SelectedClientFlight == null || SelectedClientSeat == null
            || SelectedClientSeat.FlightId != SelectedClientFlight.Id)
        {
            ClientStatusMessage = "Выберите рейс и свободное место.";
            return;
        }

        if (!SelectedClientSeat.IsFree)
        {
            ClientStatusMessage = "Выбранное место уже занято. Выберите свободное место (зелёное).";
            return;
        }

        double.TryParse(BaggageWeightText.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var weight);
        var bType = SelectedBaggageType.Split(' ')[0];
        if (SelectedBaggageType.StartsWith("Ручная")) bType = "Ручная кладь";

        var userId = CurrentUser?.Id ?? 2;
        if (Database.BookSeat(SelectedClientSeat.Id, userId, bType, weight, BaggagePrice, TotalPrice, PayNow, out var error))
        {
            ClientStatusMessage = $"Билет успешно оформлен (место {SelectedClientSeat.SeatNumber})! Перейдите во вкладку «Мои билеты».";
            SelectedClientSeat = null;
            LoadClientFlights();
            LoadMyBookings();
        }
        else
        {
            ClientStatusMessage = error;
        }
    }

    public void LoadMyBookings()
    {
        MyBookings.Clear();
        var userId = CurrentUser?.Id ?? 2;
        var list = Database.GetMyBookings(userId);
        foreach (var b in list) MyBookings.Add(b);
        SelectedBooking = null;
    }

    [RelayCommand]
    private void PayBooking()
    {
        if (SelectedBooking == null) return;
        Database.PayBooking(SelectedBooking.Id);
        ClientStatusMessage = $"Бронь #{SelectedBooking.Id} оплачена!";
        LoadMyBookings();
        LoadClientFlights();
    }

    [RelayCommand]
    private void RequestCancelBooking()
    {
        if (SelectedBooking == null) return;
        Database.RequestCancelBooking(SelectedBooking.Id);
        ClientStatusMessage = $"Запрос на отмену брони #{SelectedBooking.Id} отправлен.";
        LoadMyBookings();
    }
}
