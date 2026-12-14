using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AirportApp;

public partial class SeatSelectionWindow : Window
{
    private const string AnyPosition = "Любое";
    private readonly Dictionary<Seat, Button> _seatButtons = new();
    private readonly IReadOnlyList<Seat> _selectableSeats = Array.Empty<Seat>();
    private readonly bool _isStaff;

    public SeatSelectionWindow()
    {
        InitializeComponent();
    }

    public SeatSelectionWindow(Flight flight, IReadOnlyList<Seat> seats, Seat? previousSelection, bool isStaff = false) : this()
    {
        _isStaff = isStaff;
        FlightHeading.Text = $"{flight.FlightNumber} · {flight.RouteDisplay}";
        FlightDate.Text = $"{flight.DateDisplay} · {flight.AircraftModel}";
        _selectableSeats = seats.Where(CanSelect).ToArray();
        NoSeatsMessage.IsVisible = _selectableSeats.Count == 0;
        if (_isStaff)
        {
            SeatListHeading.Text = "Список мест";
            NoSeatsMessage.Text = "На этом рейсе нет мест.";
        }
        BuildSeatMap(CabinLayout.ForSavedSeats(flight.AircraftModel, seats), seats);

        SeatList.SelectionChanged += (_, _) => UpdateSelection();
        SeatPreference.SelectionChanged += (_, _) => SortSeats();
        SeatPreference.ItemsSource = new[] { AnyPosition, Seat.WindowPosition, Seat.AislePosition, Seat.MiddlePosition };
        SeatPreference.SelectedIndex = 0;
        SeatList.SelectedItem = _selectableSeats.FirstOrDefault(seat => seat.Id == previousSelection?.Id);
        UpdateSelection();
    }

    private void BuildSeatMap(CabinLayout layout, IReadOnlyList<Seat> seats)
    {
        bool wideCabin = layout.SeatBlocks.Length > 2;
        if (wideCabin)
            Width = 1180;

        var columns = new Dictionary<char, (int Index, string Position)>();
        SeatMap.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(28)));
        SeatMap.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var blockIndex = 0; blockIndex < layout.SeatBlocks.Length; blockIndex++)
        {
            if (blockIndex > 0)
                SeatMap.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(24)));

            var block = layout.SeatBlocks[blockIndex];
            for (var seatIndex = 0; seatIndex < block.Length; seatIndex++)
            {
                var letter = block[seatIndex];
                var columnIndex = SeatMap.ColumnDefinitions.Count;
                SeatMap.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                columns.Add(letter, (columnIndex, layout.PositionOf(blockIndex, seatIndex)));
                AddToMap(new TextBlock
                {
                    Text = letter.ToString(),
                    HorizontalAlignment = HorizontalAlignment.Center
                }, 0, columnIndex);
            }
        }

        string? previousClass = null;
        foreach (var row in seats.Where(seat => seat.SeatNumber.Length > 1).GroupBy(seat => seat.SeatNumber[..^1]))
        {
            var seatClass = row.First().SeatClass;
            if (seatClass != previousClass)
            {
                AddClassHeading(seatClass, addDivider: previousClass != null);
                previousClass = seatClass;
            }

            var rowIndex = SeatMap.RowDefinitions.Count;
            SeatMap.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            AddToMap(new TextBlock
            {
                Text = row.Key,
                VerticalAlignment = VerticalAlignment.Center
            }, rowIndex, 0);

            foreach (var seat in row)
            {
                if (!columns.TryGetValue(seat.SeatNumber[^1], out var column))
                    continue;

                seat.PositionDisplay = column.Position;
                var button = new Button { Content = seat.SeatNumber, IsEnabled = CanSelect(seat) };
                var description = $"{seat.SeatNumber} · {seat.PositionDisplay} · {seat.SeatClass} · {seat.Status}";
                if (_isStaff && !string.IsNullOrEmpty(seat.PassengerName))
                    description += $" · {seat.PassengerName}";
                ToolTip.SetTip(button, description);
                ToolTip.SetShowOnDisabled(button, true);
                AutomationProperties.SetName(button, description);
                button.Classes.Add("seat");
                button.Classes.Set("wide", wideCabin);
                button.Classes.Set("free", seat.IsFree);
                button.Click += (_, _) =>
                {
                    SeatList.SelectedItem = seat;
                    SeatList.ScrollIntoView(seat);
                };
                _seatButtons.Add(seat, button);
                AddToMap(button, rowIndex, column.Index);
            }
        }
    }

    private void AddClassHeading(string seatClass, bool addDivider)
    {
        var heading = new StackPanel { Spacing = 4, Margin = new Thickness(2, 4, 2, 2) };
        if (addDivider)
        {
            heading.Children.Add(new Border
            {
                Height = 4,
                Background = Brushes.SlateGray,
                CornerRadius = new CornerRadius(2)
            });
        }

        heading.Children.Add(new TextBlock
        {
            Text = seatClass == "Бизнес" ? "Бизнес-класс" : seatClass == "Эконом" ? "Экономкласс" : seatClass,
            Foreground = Brushes.DarkSlateGray,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        });
        var rowIndex = SeatMap.RowDefinitions.Count;
        SeatMap.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Grid.SetColumnSpan(heading, SeatMap.ColumnDefinitions.Count - 1);
        AddToMap(heading, rowIndex, 1);
    }

    private bool CanSelect(Seat seat) => _isStaff || seat.IsFree;

    private void AddToMap(Control control, int row, int column)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        SeatMap.Children.Add(control);
    }

    private void SortSeats()
    {
        var selection = SeatList.SelectedItem;
        var preference = SeatPreference.SelectedItem as string;
        SeatList.ItemsSource = _selectableSeats
            .OrderByDescending(seat => seat.PositionDisplay == preference)
            .ThenBy(seat => seat.SeatNumber)
            .ToArray();
        SeatList.SelectedItem = selection;

        PreferenceLegend.IsVisible = preference != AnyPosition;
        foreach (var (seat, button) in _seatButtons)
            button.Classes.Set("preferred", CanSelect(seat) && seat.PositionDisplay == preference);
    }

    private void UpdateSelection()
    {
        var selected = SeatList.SelectedItem as Seat;
        foreach (var (seat, button) in _seatButtons)
            button.Classes.Set("selected", seat == selected);

        if (selected == null)
            SelectionSummary.Text = _isStaff ? "Выберите место" : "Выберите свободное место";
        else
            SelectionSummary.Text = $"Место {selected.SeatNumber} · {selected.PositionDisplay} · "
                + (_isStaff ? selected.Status : selected.PriceDisplay);

        ConfirmButton.IsEnabled = selected != null && CanSelect(selected);
    }

    private void CancelSelection(object? sender, RoutedEventArgs e) => Close();

    private void ConfirmSelection(object? sender, RoutedEventArgs e)
    {
        if (SeatList.SelectedItem is Seat seat && CanSelect(seat))
            Close(seat);
    }
}
