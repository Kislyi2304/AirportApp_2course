using System.Collections.Generic;
using System.Linq;

namespace AirportApp;

internal sealed record CabinLayout(int RowCount, int BusinessRows, params string[] SeatBlocks)
{
    internal const string DefaultAircraft = "Boeing 737";
    private const int BusinessRowCount = 2;

    internal static CabinLayout Legacy { get; } = new(8, 1, "ABC", "DEF");

    private static readonly IReadOnlyDictionary<string, CabinLayout> Layouts = new Dictionary<string, CabinLayout>
    {
        ["Airbus A320"] = new(12, BusinessRowCount, "ABC", "DEF"),
        ["Boeing 747"] = new(10, BusinessRowCount, "AB", "CD"),
        [DefaultAircraft] = new(8, BusinessRowCount, "ABC", "DEF"),
        ["Airbus A220"] = new(9, BusinessRowCount, "AB", "CDE"),
        ["Boeing 777"] = new(14, BusinessRowCount, "ABC", "DEFG", "HJK")
    };

    internal static IReadOnlyList<string> AircraftModels { get; } = Layouts.Keys.ToArray();

    internal static CabinLayout ForModel(string aircraft) => Layouts.TryGetValue(aircraft, out var layout)
        ? layout
        : Legacy;

    internal static CabinLayout ForSavedSeats(string aircraft, IReadOnlyList<Seat> seats)
    {
        var layout = ForModel(aircraft);
        var expectedLetters = string.Concat(layout.SeatBlocks);
        var savedLetters = seats.Where(seat => seat.SeatNumber.Length > 0)
            .Select(seat => seat.SeatNumber[^1]);
        return savedLetters.ToHashSet().SetEquals(expectedLetters) ? layout : Legacy;
    }

    internal string PositionOf(int blockIndex, int seatIndex)
    {
        bool isFirstInBlock = seatIndex == 0;
        bool isLastInBlock = seatIndex == SeatBlocks[blockIndex].Length - 1;
        bool isFirstBlock = blockIndex == 0;
        bool isLastBlock = blockIndex == SeatBlocks.Length - 1;

        if ((isFirstBlock && isFirstInBlock) || (isLastBlock && isLastInBlock))
            return Seat.WindowPosition;
        if (isFirstInBlock || isLastInBlock)
            return Seat.AislePosition;
        return Seat.MiddlePosition;
    }
}
