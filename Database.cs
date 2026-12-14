using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace AirportApp;

public class Database
{
    private static readonly string DbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "airport.db");
    private static readonly string ConnectionString = $"Data Source={DbPath};";

    public static SqliteConnection GetConnection()
    {
        var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        conn.CreateFunction<string, string, bool>("contains_ignore_case",
            (value, query) => value.Contains(query, StringComparison.OrdinalIgnoreCase),
            isDeterministic: true);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys = ON;";
        cmd.ExecuteNonQuery();
        return conn;
    }

    public static void Initialize()
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS Users (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FullName TEXT NOT NULL,
                Login TEXT NOT NULL UNIQUE,
                Password TEXT NOT NULL,
                Role TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Flights (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FlightNumber TEXT NOT NULL UNIQUE,
                Airline TEXT NOT NULL,
                Origin TEXT NOT NULL,
                Destination TEXT NOT NULL,
                DepartureTime TEXT NOT NULL,
                Status TEXT NOT NULL,
                BasePrice REAL NOT NULL,
                AircraftModel TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Seats (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FlightId INTEGER NOT NULL,
                SeatNumber TEXT NOT NULL,
                SeatClass TEXT NOT NULL,
                Status TEXT NOT NULL,
                Price REAL NOT NULL,
                FOREIGN KEY (FlightId) REFERENCES Flights(Id) ON DELETE CASCADE,
                UNIQUE (FlightId, SeatNumber)
            );

            CREATE TABLE IF NOT EXISTS Bookings (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                SeatId INTEGER NOT NULL UNIQUE,
                UserId INTEGER NOT NULL,
                Status TEXT NOT NULL,
                Price REAL NOT NULL,
                HasCancelRequest INTEGER NOT NULL DEFAULT 0,
                FOREIGN KEY (SeatId) REFERENCES Seats(Id) ON DELETE CASCADE,
                FOREIGN KEY (UserId) REFERENCES Users(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Baggage (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                BookingId INTEGER NOT NULL,
                BaggageType TEXT NOT NULL,
                WeightKg REAL NOT NULL,
                Price REAL NOT NULL,
                IsConfirmed INTEGER NOT NULL DEFAULT 0,
                FOREIGN KEY (BookingId) REFERENCES Bookings(Id) ON DELETE CASCADE
            );
        ";
        cmd.ExecuteNonQuery();

        UpgradeLegacySeats(conn);

        // проверка наличия дефолт пользователей (admin/123 и client/123)
        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM Users;";
        if (Convert.ToInt32(countCmd.ExecuteScalar()) == 0)
        {
            SeedInitialData(conn);
        }
    }

    private static void UpgradeLegacySeats(SqliteConnection conn)
    {
        using var tx = conn.BeginTransaction();
        using var query = conn.CreateCommand();
        query.Transaction = tx;
        query.CommandText = "PRAGMA user_version;";
        if (Convert.ToInt32(query.ExecuteScalar()) >= 1)
            return;

        query.CommandText = @"
            SELECT f.Id, f.BasePrice
            FROM Flights f
            WHERE (SELECT COUNT(*) FROM Seats s WHERE s.FlightId = f.Id) < @SeatCount;";
        query.Parameters.AddWithValue("@SeatCount", CabinLayout.Legacy.RowCount * CabinLayout.Legacy.SeatBlocks.Sum(block => block.Length));

        var flights = new List<(int Id, decimal Price)>();
        using (var reader = query.ExecuteReader())
        {
            while (reader.Read())
                flights.Add((reader.GetInt32(0), Convert.ToDecimal(reader.GetDouble(1))));
        }

        foreach (var (id, price) in flights)
            GenerateSeats(conn, tx, id, price, CabinLayout.Legacy);

        ExecuteNonQuery(conn, tx, "PRAGMA user_version = 1;");

        tx.Commit();
    }

    public static string HashPassword(string password)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(password));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private static void SeedInitialData(SqliteConnection conn)
    {
        using var tx = conn.BeginTransaction();
        try
        {
            var adminPass = HashPassword("123");
            var clientPass = HashPassword("123");
            
            ExecuteNonQuery(conn, tx, $"INSERT INTO Users (FullName, Login, Password, Role) VALUES ('Администратор', 'admin', '{adminPass}', 'Admin');");
            ExecuteNonQuery(conn, tx, $"INSERT INTO Users (FullName, Login, Password, Role) VALUES ('Пассажир', 'client', '{clientPass}', 'Client');");

            // дефолт рейсы
            var f1 = InsertFlight(conn, tx, "B2-783", "Belavia", "Минск", "Москва", DateTime.Today.AddDays(1).AddHours(10).AddMinutes(30), 240, "Boeing 737");
            var f2 = InsertFlight(conn, tx, "B2-891", "Belavia", "Минск", "Стамбул", DateTime.Today.AddDays(2).AddHours(14).AddMinutes(15), 580, "Airbus A320");
            var f3 = InsertFlight(conn, tx, "B2-717", "Belavia", "Минск", "Дубай", DateTime.Today.AddDays(3).AddHours(6).AddMinutes(45), 850, "Boeing 737");
            
            GenerateSeats(conn, tx, f1, 240, CabinLayout.ForModel("Boeing 737"));
            GenerateSeats(conn, tx, f2, 580, CabinLayout.ForModel("Airbus A320"));
            GenerateSeats(conn, tx, f3, 850, CabinLayout.ForModel("Boeing 737"));
            
            var seat01A = GetSeatId(conn, tx, f1, "01A");
            ExecuteNonQuery(conn, tx, $"UPDATE Seats SET Status = 'Оплачено' WHERE Id = {seat01A};");
            var b1 = InsertBooking(conn, tx, seat01A, 2, "Оплачена", 480, 0);
            ExecuteNonQuery(conn, tx, $"INSERT INTO Baggage (BookingId, BaggageType, WeightKg, Price, IsConfirmed) VALUES ({b1}, 'Чемодан', 20.0, 40.0, 0);");

            var seat01B = GetSeatId(conn, tx, f1, "01B");
            ExecuteNonQuery(conn, tx, $"UPDATE Seats SET Status = 'Забронировано' WHERE Id = {seat01B};");
            var b2 = InsertBooking(conn, tx, seat01B, 2, "Ожидает оплаты", 440, 1);
            ExecuteNonQuery(conn, tx, $"INSERT INTO Baggage (BookingId, BaggageType, WeightKg, Price, IsConfirmed) VALUES ({b2}, 'Ручная кладь', 8.0, 0.0, 0);");

            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public static User? Login(string login, string password)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, FullName, Login, Password, Role FROM Users WHERE LOWER(Login) = LOWER(@Login) AND Password = @Password;";
        cmd.Parameters.AddWithValue("@Login", login.Trim());
        cmd.Parameters.AddWithValue("@Password", HashPassword(password.Trim()));

        using var r = cmd.ExecuteReader();
        if (r.Read())
        {
            return new User
            {
                Id = r.GetInt32(0),
                FullName = r.GetString(1),
                Login = r.GetString(2),
                Password = r.GetString(3),
                Role = r.GetString(4)
            };
        }
        return null;
    }

    public static bool Register(string fullName, string login, string password, string role, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(fullName))
        {
            error = "Заполните все обязательные поля.";
            return false;
        }

        try
        {
            using var conn = GetConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Users (FullName, Login, Password, Role) VALUES (@Name, @Login, @Password, @Role);";
            cmd.Parameters.AddWithValue("@Name", fullName.Trim());
            cmd.Parameters.AddWithValue("@Login", login.Trim());
            cmd.Parameters.AddWithValue("@Password", HashPassword(password.Trim()));
            cmd.Parameters.AddWithValue("@Role", role);
            cmd.ExecuteNonQuery();
            return true;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            error = "Пользователь с таким логином уже существует.";
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static List<Flight> GetFlights(string search = "")
    {
        var list = new List<Flight>();
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();

        var sql = @"
            SELECT f.Id, f.FlightNumber, f.Airline, f.Origin, f.Destination, f.DepartureTime, f.Status, f.BasePrice, f.AircraftModel,
                   SUM(CASE WHEN s.Status = 'Свободно' THEN 1 ELSE 0 END) AS FreeSeats,
                   SUM(CASE WHEN s.Status = 'Забронировано' THEN 1 ELSE 0 END) AS BookedSeats,
                   SUM(CASE WHEN s.Status = 'Оплачено' THEN 1 ELSE 0 END) AS PaidSeats
            FROM Flights f
            LEFT JOIN Seats s ON f.Id = s.FlightId
            WHERE 1=1
        ";

        if (!string.IsNullOrWhiteSpace(search))
        {
            sql += @" AND (contains_ignore_case(f.Origin, @Search)
                       OR contains_ignore_case(f.Destination, @Search)
                       OR contains_ignore_case(f.FlightNumber, @Search)
                       OR contains_ignore_case(f.Airline, @Search))";
            cmd.Parameters.AddWithValue("@Search", search.Trim());
        }

        sql += " GROUP BY f.Id ORDER BY f.DepartureTime ASC;";
        cmd.CommandText = sql;

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new Flight
            {
                Id = r.GetInt32(0),
                FlightNumber = r.GetString(1),
                Airline = r.GetString(2),
                Origin = r.GetString(3),
                Destination = r.GetString(4),
                DepartureTime = DateTime.Parse(r.GetString(5)),
                Status = r.GetString(6),
                BasePrice = Convert.ToDecimal(r.GetDouble(7)),
                AircraftModel = r.GetString(8),
                FreeSeats = r.IsDBNull(9) ? 0 : Convert.ToInt32(r.GetInt64(9)),
                BookedSeats = r.IsDBNull(10) ? 0 : Convert.ToInt32(r.GetInt64(10)),
                PaidSeats = r.IsDBNull(11) ? 0 : Convert.ToInt32(r.GetInt64(11))
            });
        }
        return list;
    }

    public static void AddFlight(Flight flight)
    {
        using var conn = GetConnection();
        using var tx = conn.BeginTransaction();
        try
        {
            var flightId = InsertFlight(conn, tx, flight.FlightNumber, flight.Airline, flight.Origin, flight.Destination,
                flight.DepartureTime, flight.BasePrice, flight.AircraftModel);

            GenerateSeats(conn, tx, flightId, flight.BasePrice, CabinLayout.ForModel(flight.AircraftModel));
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public static void UpdateFlight(Flight flight)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE Flights
            SET FlightNumber = @FlightNumber, Airline = @Airline, Origin = @Origin, Destination = @Destination,
                DepartureTime = @DepartureTime, Status = @Status, BasePrice = @BasePrice
            WHERE Id = @Id;";
        cmd.Parameters.AddWithValue("@FlightNumber", flight.FlightNumber);
        cmd.Parameters.AddWithValue("@Airline", flight.Airline);
        cmd.Parameters.AddWithValue("@Origin", flight.Origin);
        cmd.Parameters.AddWithValue("@Destination", flight.Destination);
        cmd.Parameters.AddWithValue("@DepartureTime", flight.DepartureTime.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.Parameters.AddWithValue("@Status", flight.Status);
        cmd.Parameters.AddWithValue("@BasePrice", (double)flight.BasePrice);
        cmd.Parameters.AddWithValue("@Id", flight.Id);
        cmd.ExecuteNonQuery();
    }

    public static void DeleteFlight(int flightId)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Flights WHERE Id = @Id;";
        cmd.Parameters.AddWithValue("@Id", flightId);
        cmd.ExecuteNonQuery();
    }

    public static List<Seat> GetSeats(int flightId, string statusFilter = "Все")
    {
        var list = new List<Seat>();
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();

        var sql = @"
            SELECT s.Id, s.FlightId, s.SeatNumber, s.SeatClass, s.Status, s.Price,
                   b.Id AS BookingId, u.FullName AS PassengerName, b.HasCancelRequest
            FROM Seats s
            LEFT JOIN Bookings b ON s.Id = b.SeatId AND b.Status != 'Отменена'
            LEFT JOIN Users u ON b.UserId = u.Id
            WHERE s.FlightId = @FlightId
        ";

        if (statusFilter == "Свободно") sql += " AND s.Status = 'Свободно'";
        else if (statusFilter == "Забронировано") sql += " AND s.Status = 'Забронировано'";
        else if (statusFilter == "Оплачено") sql += " AND s.Status = 'Оплачено'";

        sql += " ORDER BY s.SeatNumber ASC;";
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("@FlightId", flightId);

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new Seat
            {
                Id = r.GetInt32(0),
                FlightId = r.GetInt32(1),
                SeatNumber = r.GetString(2),
                SeatClass = r.GetString(3),
                Status = r.GetString(4),
                Price = Convert.ToDecimal(r.GetDouble(5)),
                BookingId = r.IsDBNull(6) ? null : r.GetInt32(6),
                PassengerName = r.IsDBNull(7) ? null : r.GetString(7),
                HasCancelRequest = !r.IsDBNull(8) && r.GetInt32(8) == 1
            });
        }
        return list;
    }

    public static bool BookSeat(int seatId, int userId, string baggageType, double weight, decimal baggagePrice, decimal totalPrice, bool payNow, out string error)
    {
        error = string.Empty;
        using var conn = GetConnection();
        using var tx = conn.BeginTransaction();
        try
        {
            using (var checkCmd = conn.CreateCommand())
            {
                checkCmd.Transaction = tx;
                checkCmd.CommandText = "SELECT Status FROM Seats WHERE Id = @Id;";
                checkCmd.Parameters.AddWithValue("@Id", seatId);
                var st = checkCmd.ExecuteScalar()?.ToString();
                if (st != "Свободно")
                {
                    error = "Выбранное место уже занято.";
                    return false;
                }
            }

            var bookingStatus = payNow ? "Оплачена" : "Ожидает оплаты";
            var seatStatus = payNow ? "Оплачено" : "Забронировано";
            
            int bookingId;
            using (var bookCmd = conn.CreateCommand())
            {
                bookCmd.Transaction = tx;
                bookCmd.CommandText = @"
                    INSERT INTO Bookings (SeatId, UserId, Status, Price, HasCancelRequest)
                    VALUES (@SeatId, @UserId, @Status, @Price, 0);
                    SELECT last_insert_rowid();";
                bookCmd.Parameters.AddWithValue("@SeatId", seatId);
                bookCmd.Parameters.AddWithValue("@UserId", userId);
                bookCmd.Parameters.AddWithValue("@Status", bookingStatus);
                bookCmd.Parameters.AddWithValue("@Price", (double)totalPrice);
                bookingId = Convert.ToInt32(bookCmd.ExecuteScalar());
            }
            
            using (var seatCmd = conn.CreateCommand())
            {
                seatCmd.Transaction = tx;
                seatCmd.CommandText = "UPDATE Seats SET Status = @Status WHERE Id = @Id;";
                seatCmd.Parameters.AddWithValue("@Status", seatStatus);
                seatCmd.Parameters.AddWithValue("@Id", seatId);
                seatCmd.ExecuteNonQuery();
            }
            
            using (var bagCmd = conn.CreateCommand())
            {
                bagCmd.Transaction = tx;
                bagCmd.CommandText = @"
                    INSERT INTO Baggage (BookingId, BaggageType, WeightKg, Price, IsConfirmed)
                    VALUES (@BookingId, @Type, @Weight, @Price, 0);";
                bagCmd.Parameters.AddWithValue("@BookingId", bookingId);
                bagCmd.Parameters.AddWithValue("@Type", baggageType);
                bagCmd.Parameters.AddWithValue("@Weight", weight);
                bagCmd.Parameters.AddWithValue("@Price", (double)baggagePrice);
                bagCmd.ExecuteNonQuery();
            }

            tx.Commit();
            return true;
        }
        catch (Exception ex)
        {
            tx.Rollback();
            error = ex.Message;
            return false;
        }
    }

    public static List<Booking> GetMyBookings(int userId)
    {
        var list = new List<Booking>();
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT b.Id, b.SeatId, b.UserId, u.FullName, f.FlightNumber, f.Origin, f.Destination, f.DepartureTime,
                   s.SeatNumber, b.Status, b.Price, b.HasCancelRequest,
                   bg.BaggageType, bg.WeightKg, bg.IsConfirmed
            FROM Bookings b
            JOIN Seats s ON b.SeatId = s.Id
            JOIN Flights f ON s.FlightId = f.Id
            JOIN Users u ON b.UserId = u.Id
            LEFT JOIN Baggage bg ON b.Id = bg.BookingId
            WHERE b.UserId = @UserId
            ORDER BY b.Id DESC;";
        cmd.Parameters.AddWithValue("@UserId", userId);

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var bType = r.IsDBNull(12) ? "Нет" : r.GetString(12);
            var bWeight = r.IsDBNull(13) ? 0.0 : r.GetDouble(13);
            var bConf = !r.IsDBNull(14) && r.GetInt32(14) == 1;

            list.Add(new Booking
            {
                Id = r.GetInt32(0),
                SeatId = r.GetInt32(1),
                UserId = r.GetInt32(2),
                PassengerName = r.GetString(3),
                FlightNumber = r.GetString(4),
                Route = $"{r.GetString(5)} ➔ {r.GetString(6)}",
                DepartureTime = DateTime.Parse(r.GetString(7)),
                SeatNumber = r.GetString(8),
                Status = r.GetString(9),
                Price = Convert.ToDecimal(r.GetDouble(10)),
                HasCancelRequest = r.GetInt32(11) == 1,
                BaggageInfo = $"{bType} ({bWeight:F1} кг)",
                BaggageStatus = bConf ? "✓ Зарегистрирован" : "⏳ Не подтвержден"
            });
        }
        return list;
    }

    public static void PayBooking(int bookingId)
    {
        using var conn = GetConnection();
        using var tx = conn.BeginTransaction();
        try
        {
            int seatId = 0;
            using (var getCmd = conn.CreateCommand())
            {
                getCmd.Transaction = tx;
                getCmd.CommandText = "SELECT SeatId FROM Bookings WHERE Id = @Id;";
                getCmd.Parameters.AddWithValue("@Id", bookingId);
                seatId = Convert.ToInt32(getCmd.ExecuteScalar());
            }

            ExecuteNonQuery(conn, tx, $"UPDATE Bookings SET Status = 'Оплачена' WHERE Id = {bookingId};");
            ExecuteNonQuery(conn, tx, $"UPDATE Seats SET Status = 'Оплачено' WHERE Id = {seatId};");
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public static void RequestCancelBooking(int bookingId)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Bookings SET HasCancelRequest = 1 WHERE Id = @Id;";
        cmd.Parameters.AddWithValue("@Id", bookingId);
        cmd.ExecuteNonQuery();
    }

    public static void AdminCancelBooking(int bookingId)
    {
        using var conn = GetConnection();
        using var tx = conn.BeginTransaction();
        try
        {
            int seatId = 0;
            using (var getCmd = conn.CreateCommand())
            {
                getCmd.Transaction = tx;
                getCmd.CommandText = "SELECT SeatId FROM Bookings WHERE Id = @Id;";
                getCmd.Parameters.AddWithValue("@Id", bookingId);
                seatId = Convert.ToInt32(getCmd.ExecuteScalar());
            }

            ExecuteNonQuery(conn, tx, $"UPDATE Bookings SET Status = 'Отменена', HasCancelRequest = 0 WHERE Id = {bookingId};");
            ExecuteNonQuery(conn, tx, $"UPDATE Seats SET Status = 'Свободно' WHERE Id = {seatId};");
            tx.Commit();
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    public static List<BaggageItem> GetBaggageList(string query = "")
    {
        var list = new List<BaggageItem>();
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();

        var sql = @"
            SELECT bg.Id, bg.BookingId, f.FlightNumber, u.FullName, s.SeatNumber, bg.BaggageType, bg.WeightKg, bg.Price, bg.IsConfirmed
            FROM Baggage bg
            JOIN Bookings b ON bg.BookingId = b.Id
            JOIN Seats s ON b.SeatId = s.Id
            JOIN Flights f ON s.FlightId = f.Id
            JOIN Users u ON b.UserId = u.Id
            WHERE b.Status != 'Отменена'
        ";

        if (!string.IsNullOrWhiteSpace(query))
        {
            sql += @" AND (contains_ignore_case(u.FullName, @Query)
                       OR contains_ignore_case(f.FlightNumber, @Query)
                       OR contains_ignore_case(s.SeatNumber, @Query))";
            cmd.Parameters.AddWithValue("@Query", query.Trim());
        }

        sql += " ORDER BY bg.IsConfirmed ASC, f.DepartureTime ASC;";
        cmd.CommandText = sql;

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new BaggageItem
            {
                Id = r.GetInt32(0),
                BookingId = r.GetInt32(1),
                FlightNumber = r.GetString(2),
                PassengerName = r.GetString(3),
                SeatNumber = r.GetString(4),
                BaggageType = r.GetString(5),
                WeightKg = r.GetDouble(6),
                Price = Convert.ToDecimal(r.GetDouble(7)),
                IsConfirmed = r.GetInt32(8) == 1
            });
        }
        return list;
    }

    public static void ConfirmBaggage(int baggageId, double? verifiedWeight = null)
    {
        using var conn = GetConnection();
        using var cmd = conn.CreateCommand();
        if (verifiedWeight.HasValue && verifiedWeight.Value > 0)
        {
            cmd.CommandText = "UPDATE Baggage SET IsConfirmed = 1, WeightKg = @Weight WHERE Id = @Id;";
            cmd.Parameters.AddWithValue("@Weight", verifiedWeight.Value);
        }
        else
        {
            cmd.CommandText = "UPDATE Baggage SET IsConfirmed = 1 WHERE Id = @Id;";
        }
        cmd.Parameters.AddWithValue("@Id", baggageId);
        cmd.ExecuteNonQuery();
    }

    private static int InsertFlight(SqliteConnection conn, SqliteTransaction tx, string flightNum, string airline,
        string origin, string dest, DateTime depTime, decimal price, string aircraft)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT INTO Flights (FlightNumber, Airline, Origin, Destination, DepartureTime, Status, BasePrice, AircraftModel)
            VALUES (@FlightNumber, @Airline, @Origin, @Destination, @DepartureTime, 'По расписанию', @BasePrice, @Aircraft);
            SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@FlightNumber", flightNum);
        cmd.Parameters.AddWithValue("@Airline", airline);
        cmd.Parameters.AddWithValue("@Origin", origin);
        cmd.Parameters.AddWithValue("@Destination", dest);
        cmd.Parameters.AddWithValue("@DepartureTime", depTime.ToString("yyyy-MM-dd HH:mm:ss"));
        cmd.Parameters.AddWithValue("@BasePrice", (double)price);
        cmd.Parameters.AddWithValue("@Aircraft", aircraft);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void GenerateSeats(SqliteConnection conn, SqliteTransaction tx, int flightId, decimal basePrice, CabinLayout layout)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT INTO Seats (FlightId, SeatNumber, SeatClass, Status, Price)
            VALUES (@FlightId, @SeatNumber, @SeatClass, 'Свободно', @Price)
            ON CONFLICT (FlightId, SeatNumber) DO NOTHING;";
        cmd.Parameters.AddWithValue("@FlightId", flightId);
        var seatNumber = cmd.Parameters.Add("@SeatNumber", SqliteType.Text);
        var seatClass = cmd.Parameters.Add("@SeatClass", SqliteType.Text);
        var price = cmd.Parameters.Add("@Price", SqliteType.Real);

        var letters = string.Concat(layout.SeatBlocks);
        for (int row = 1; row <= layout.RowCount; row++)
        {
            bool isBusiness = row <= layout.BusinessRows;
            seatClass.Value = isBusiness ? "Бизнес" : "Эконом";
            price.Value = (double)(isBusiness ? basePrice * 1.6m : basePrice);
            foreach (var letter in letters)
            {
                seatNumber.Value = $"{row:D2}{letter}";
                cmd.ExecuteNonQuery();
            }
        }
    }

    private static int GetSeatId(SqliteConnection conn, SqliteTransaction tx, int flightId, string seatNumber)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT Id FROM Seats WHERE FlightId = @FlightId AND SeatNumber = @SeatNumber;";
        cmd.Parameters.AddWithValue("@FlightId", flightId);
        cmd.Parameters.AddWithValue("@SeatNumber", seatNumber);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static int InsertBooking(SqliteConnection conn, SqliteTransaction tx, int seatId, int userId, string status, decimal price, int hasCancel)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
            INSERT INTO Bookings (SeatId, UserId, Status, Price, HasCancelRequest)
            VALUES (@SeatId, @UserId, @Status, @Price, @HasCancel);
            SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@SeatId", seatId);
        cmd.Parameters.AddWithValue("@UserId", userId);
        cmd.Parameters.AddWithValue("@Status", status);
        cmd.Parameters.AddWithValue("@Price", (double)price);
        cmd.Parameters.AddWithValue("@HasCancel", hasCancel);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void ExecuteNonQuery(SqliteConnection conn, SqliteTransaction tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
