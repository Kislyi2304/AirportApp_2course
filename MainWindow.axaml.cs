using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AirportApp;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private async void ChooseAdminSeat(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { IsAdmin: true, SelectedAdminFlight: { } flight } viewModel)
            return;

        var picker = new SeatSelectionWindow(flight, Database.GetSeats(flight.Id), viewModel.SelectedAdminSeat, isStaff: true);
        var selection = await picker.ShowDialog<Seat?>(this);
        if (selection != null && viewModel.SelectedAdminFlight?.Id == selection.FlightId)
            viewModel.SelectAdminSeat(selection);
    }

    private async void ChooseClientSeat(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { IsClient: true, SelectedClientFlight: { } flight } viewModel)
            return;

        var picker = new SeatSelectionWindow(flight, Database.GetSeats(flight.Id), viewModel.SelectedClientSeat);
        var selection = await picker.ShowDialog<Seat?>(this);
        if (selection != null && viewModel.SelectedClientFlight?.Id == selection.FlightId)
            viewModel.SelectedClientSeat = selection;
    }
}
