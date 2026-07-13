using TrainReservation.Client;
using TrainReservation.Contracts;

// Base URLs are configuration, not compiled-in knowledge: the services could live on
// other machines and nothing about this client would change.
var trainUrl = Environment.GetEnvironmentVariable("TRAIN_SERVICE_URL") ?? "http://localhost:5001";
var bookingUrl = Environment.GetEnvironmentVariable("BOOKING_SERVICE_URL") ?? "http://localhost:5002";

var api = new ApiGateway(trainUrl, bookingUrl);

Console.WriteLine();
Ui.Banner("Train Reservation — Thin REST Client");
Ui.Info($"  TrainService   (A): {trainUrl}");
Ui.Info($"  BookingService (B): {bookingUrl}");

if (args.Contains("--demo") || args.Contains("demo"))
    return await new DemoRunner(api).RunAsync();

await MenuLoop();
return 0;

async Task MenuLoop()
{
    while (true)
    {
        Console.WriteLine();
        Ui.Section("Menu");
        Console.WriteLine("""
              1) List trains                 7) List passengers
              2) Create train                8) Create passenger
              3) Delete train                9) Delete passenger
              4) List schedules             10) List reservations
              5) Create schedule            11) Book a reservation
              6) Delete schedule            12) Cancel a reservation
                                            13) Reservation detail (joins A + B)

              d) Run the full end-to-end demo
              q) Quit
            """);
        Console.Write("  > ");

        switch (Console.ReadLine()?.Trim().ToLowerInvariant())
        {
            case "1": await ListTrains(); break;
            case "2": await CreateTrain(); break;
            case "3": await Delete("train id", id => api.DeleteTrain(id)); break;
            case "4": await ListSchedules(); break;
            case "5": await CreateSchedule(); break;
            case "6": await Delete("schedule id", id => api.DeleteSchedule(id)); break;
            case "7": await ListPassengers(); break;
            case "8": await CreatePassenger(); break;
            case "9": await Delete("passenger id", id => api.DeletePassenger(id)); break;
            case "10": await ListReservations(); break;
            case "11": await BookReservation(); break;
            case "12": await CancelReservation(); break;
            case "13": await ReservationDetail(); break;
            case "d": await new DemoRunner(api).RunAsync(); break;
            case "q": return;
            default: Ui.Error("  Unrecognised choice."); break;
        }
    }
}

async Task ListTrains()
{
    var result = await api.GetTrains();
    if (!Ok(result)) return;

    if (result.Value!.Count == 0) { Ui.Info("  (no trains)"); return; }

    Console.WriteLine($"  {"ID",-38} {"NUMBER",-8} {"NAME",-24} {"CLASS",-11} SEATS");
    foreach (var t in result.Value)
        Console.WriteLine($"  {t.Id,-38} {t.TrainNumber,-8} {t.Name,-24} {t.Class,-11} {t.TotalSeats}");
}

async Task CreateTrain()
{
    var request = new CreateTrainRequest
    {
        TrainNumber = Ask("Train number (e.g. EX-101)"),
        Name = Ask("Name"),
        Class = Ask("Class (Economy|Business|FirstClass|Sleeper)"),
        TotalSeats = AskInt("Total seats")
    };

    var result = await api.CreateTrain(request);
    if (Ok(result)) Ui.Info($"  Created train {result.Value!.Id}");
}

async Task ListSchedules()
{
    var result = await api.GetSchedules();
    if (!Ok(result)) return;

    if (result.Value!.Count == 0) { Ui.Info("  (no schedules)"); return; }

    Console.WriteLine($"  {"ID",-38} {"ROUTE",-22} {"DEPARTS (UTC)",-18} {"FARE",-9} AVAIL");
    foreach (var s in result.Value)
        Console.WriteLine($"  {s.Id,-38} {$"{s.Origin}-{s.Destination}",-22} " +
                          $"{s.DepartureUtc:yyyy-MM-dd HH:mm}   {s.FarePerSeat,-9:0.00} {s.AvailableSeats}/{s.TotalSeats}");
}

async Task CreateSchedule()
{
    var request = new CreateScheduleRequest
    {
        TrainId = Ask("Train id"),
        Origin = Ask("Origin"),
        Destination = Ask("Destination"),
        DepartureUtc = DateTime.UtcNow.AddDays(AskInt("Departs in how many days?")),
        ArrivalUtc = DateTime.UtcNow.AddDays(AskInt("Arrives in how many days?")).AddHours(4),
        FarePerSeat = AskInt("Fare per seat"),
        TotalSeats = AskInt("Seats offered")
    };

    var result = await api.CreateSchedule(request);
    if (Ok(result)) Ui.Info($"  Created schedule {result.Value!.Id}");
}

async Task ListPassengers()
{
    var result = await api.GetPassengers();
    if (!Ok(result)) return;

    if (result.Value!.Count == 0) { Ui.Info("  (no passengers)"); return; }

    Console.WriteLine($"  {"ID",-38} {"NAME",-22} EMAIL");
    foreach (var p in result.Value)
        Console.WriteLine($"  {p.Id,-38} {p.FullName,-22} {p.Email}");
}

async Task CreatePassenger()
{
    var request = new CreatePassengerRequest
    {
        FullName = Ask("Full name"),
        Email = Ask("Email"),
        PhoneNumber = Ask("Phone (e.g. +94771234567)"),
        NationalId = Ask("National id")
    };

    var result = await api.CreatePassenger(request);
    if (Ok(result)) Ui.Info($"  Registered passenger {result.Value!.Id}");
}

async Task ListReservations()
{
    var result = await api.GetReservations();
    if (!Ok(result)) return;

    if (result.Value!.Count == 0) { Ui.Info("  (no reservations)"); return; }

    Console.WriteLine($"  {"ID",-38} {"REFERENCE",-18} {"SEATS",-6} {"FARE",-10} STATUS");
    foreach (var r in result.Value)
        Console.WriteLine($"  {r.Id,-38} {r.ReservationReference,-18} {r.SeatCount,-6} {r.TotalFare,-10:0.00} {r.Status}");
}

async Task BookReservation()
{
    var request = new CreateReservationRequest
    {
        PassengerId = Ask("Passenger id"),
        ScheduleId = Ask("Schedule id"),
        SeatCount = AskInt("Seats")
    };

    var result = await api.CreateReservation(request);
    if (Ok(result))
        Ui.Info($"  Booked {result.Value!.ReservationReference} — {result.Value.SeatCount} seat(s), " +
                $"total {result.Value.TotalFare:0.00} (priced by TrainService)");
}

async Task CancelReservation()
{
    var result = await api.CancelReservation(Ask("Reservation id"));
    if (Ok(result)) Ui.Info("  Cancelled. Seats were returned to the schedule.");
}

async Task ReservationDetail()
{
    var result = await api.GetReservationDetail(Ask("Reservation id"));
    if (!Ok(result)) return;

    var d = result.Value!;
    Ui.Info($"  Reference : {d.Reservation.ReservationReference}");
    Ui.Info($"  Passenger : {d.Passenger?.FullName ?? "(unknown)"}   [from BookingService]");
    Ui.Info($"  Schedule  : {(d.Schedule is null
        ? "(TrainService unavailable)"
        : $"{d.Schedule.Origin} -> {d.Schedule.Destination} at {d.Schedule.DepartureUtc:yyyy-MM-dd HH:mm} UTC")}   [from TrainService]");
    Ui.Info($"  Seats     : {d.Reservation.SeatCount}   Total: {d.Reservation.TotalFare:0.00}   Status: {d.Reservation.Status}");
}

async Task Delete(string prompt, Func<string, Task<ApiResult<bool>>> delete)
{
    var result = await delete(Ask(prompt));
    if (Ok(result)) Ui.Info("  Deleted.");
}

// Prints the server's own error message on failure — including which field failed validation.
bool Ok<T>(ApiResult<T> result)
{
    if (result.Success) return true;

    Ui.Error($"  [{result.StatusCode}] {result.Error}");
    return false;
}

string Ask(string prompt)
{
    Console.Write($"  {prompt}: ");
    return Console.ReadLine()?.Trim() ?? string.Empty;
}

int AskInt(string prompt)
{
    while (true)
    {
        if (int.TryParse(Ask(prompt), out var value)) return value;
        Ui.Error("  Enter a whole number.");
    }
}
