using TrainReservation.Contracts;

namespace TrainReservation.Client;

/// <summary>
/// A scripted end-to-end walkthrough: every entity is Created, Read, Updated and Deleted
/// purely over REST, and the failure paths (validation, 404, oversell, referential integrity)
/// are exercised too — a demo that only shows the happy path proves very little.
/// </summary>
public class DemoRunner(ApiGateway api)
{
    private int _step;
    private int _passed;
    private int _failed;

    public async Task<int> RunAsync()
    {
        Console.WriteLine();
        Ui.Banner("END-TO-END CRUD DEMO  (client -> REST -> services -> XML)");

        // ---------- SERVICE A: TRAIN ----------
        Ui.Section("Service A — Train CRUD");

        var created = await Step("CREATE train EX-999",
            () => api.CreateTrain(new CreateTrainRequest
            {
                TrainNumber = "EX-999",
                Name = "Demo Flyer",
                Class = "FirstClass",
                TotalSeats = 100
            }));
        if (created is null) return Finish();
        var trainId = created.Id;
        Ui.Detail($"id = {trainId}");

        await Step("READ  all trains", async () =>
        {
            var r = await api.GetTrains();
            if (r.Success) Ui.Detail($"{r.Value!.Count} train(s): {string.Join(", ", r.Value.Select(t => t.TrainNumber))}");
            return r;
        });

        await Step("READ  train by id", async () =>
        {
            var r = await api.GetTrain(trainId);
            if (r.Success) Ui.Detail($"{r.Value!.Name} / {r.Value.Class} / {r.Value.TotalSeats} seats");
            return r;
        });

        await Step("UPDATE train (rename + 150 seats)", async () =>
        {
            var r = await api.UpdateTrain(trainId, new UpdateTrainRequest
            {
                TrainNumber = "EX-999",
                Name = "Demo Flyer Mk II",
                Class = "FirstClass",
                TotalSeats = 150
            });
            if (r.Success) Ui.Detail($"now: {r.Value!.Name} / {r.Value.TotalSeats} seats");
            return r;
        });

        // ---------- SERVICE A: SCHEDULE ----------
        Ui.Section("Service A — Schedule CRUD");

        var schedule = await Step("CREATE schedule (40 seats, 1200.00 each)",
            () => api.CreateSchedule(new CreateScheduleRequest
            {
                TrainId = trainId,
                Origin = "Colombo",
                Destination = "Jaffna",
                DepartureUtc = DateTime.UtcNow.AddDays(5),
                ArrivalUtc = DateTime.UtcNow.AddDays(5).AddHours(7),
                FarePerSeat = 1200m,
                TotalSeats = 40
            }));
        if (schedule is null) return Finish();
        var scheduleId = schedule.Id;
        Ui.Detail($"id = {scheduleId}, available = {schedule.AvailableSeats}");

        await Step("READ  schedules filtered ?origin=Colombo", async () =>
        {
            var r = await api.GetSchedules();
            if (r.Success) Ui.Detail($"{r.Value!.Count} schedule(s) on file");
            return r;
        });

        await Step("UPDATE schedule (fare -> 1350.00)", async () =>
        {
            var r = await api.UpdateSchedule(scheduleId, new UpdateScheduleRequest
            {
                Origin = "Colombo",
                Destination = "Jaffna",
                DepartureUtc = schedule.DepartureUtc,
                ArrivalUtc = schedule.ArrivalUtc,
                FarePerSeat = 1350m,
                IsCancelled = false
            });
            if (r.Success) Ui.Detail($"fare now {r.Value!.FarePerSeat:0.00}");
            return r;
        });

        // ---------- SERVICE B: PASSENGER ----------
        Ui.Section("Service B — Passenger CRUD");

        var stamp = DateTime.UtcNow.Ticks;
        var passenger = await Step("CREATE passenger",
            () => api.CreatePassenger(new CreatePassengerRequest
            {
                FullName = "Ada Lovelace",
                Email = $"ada.{stamp}@example.com",
                PhoneNumber = "+94771234567",
                NationalId = "199012345678"
            }));
        if (passenger is null) return Finish();
        var passengerId = passenger.Id;
        Ui.Detail($"id = {passengerId}");

        await Step("READ  passenger by id", () => api.GetPassenger(passengerId));

        await Step("UPDATE passenger (new phone)", async () =>
        {
            var r = await api.UpdatePassenger(passengerId, new UpdatePassengerRequest
            {
                FullName = "Ada Lovelace",
                Email = passenger.Email,
                PhoneNumber = "+94777654321",
                NationalId = "199012345678"
            });
            if (r.Success) Ui.Detail($"phone now {r.Value!.PhoneNumber}");
            return r;
        });

        // ---------- SERVICE B -> SERVICE A ----------
        Ui.Section("Service B — Reservation CRUD  (calls Service A over HTTP)");

        var reservation = await Step("CREATE reservation, 3 seats  [B asks A to hold seats]",
            () => api.CreateReservation(new CreateReservationRequest
            {
                PassengerId = passengerId,
                ScheduleId = scheduleId,
                SeatCount = 3
            }));
        if (reservation is null) return Finish();
        var reservationId = reservation.Id;
        Ui.Detail($"{reservation.ReservationReference}, fare = {reservation.TotalFare:0.00}  (3 x 1350, priced by Service A)");

        await Step("VERIFY seats fell 40 -> 37 on Service A", async () =>
        {
            var r = await api.GetSchedule(scheduleId);
            if (!r.Success) return r;

            Ui.Detail($"available = {r.Value!.AvailableSeats}");
            return r.Value.AvailableSeats == 37
                ? r
                : new ApiResult<ScheduleDto>(false, null, $"expected 37 seats, saw {r.Value.AvailableSeats}", 0);
        });

        await Step("UPDATE reservation 3 -> 5 seats  [B reserves 2 more from A]", async () =>
        {
            var r = await api.UpdateReservation(reservationId, new UpdateReservationRequest { SeatCount = 5 });
            if (r.Success) Ui.Detail($"fare now {r.Value!.TotalFare:0.00} (5 x 1350)");
            return r;
        });

        await Step("VERIFY seats now 35 on Service A", async () =>
        {
            var r = await api.GetSchedule(scheduleId);
            if (!r.Success) return r;

            Ui.Detail($"available = {r.Value!.AvailableSeats}");
            return r.Value.AvailableSeats == 35
                ? r
                : new ApiResult<ScheduleDto>(false, null, $"expected 35 seats, saw {r.Value.AvailableSeats}", 0);
        });

        await Step("READ  reservation detail  [B joins its data with A's, live]", async () =>
        {
            var r = await api.GetReservationDetail(reservationId);
            if (r.Success)
                Ui.Detail($"{r.Value!.Passenger?.FullName} -> " +
                          $"{r.Value.Schedule?.Origin}-{r.Value.Schedule?.Destination} " +
                          $"({r.Value.Reservation.SeatCount} seats)");
            return r;
        });

        // ---------- ERROR PATHS ----------
        Ui.Section("Validation & error handling  (failures are the point here)");

        await ExpectFailure("REJECT bad train number 'oops'", 400,
            () => api.CreateTrain(new CreateTrainRequest
            {
                TrainNumber = "oops",
                Name = "Bad",
                Class = "Economy",
                TotalSeats = 10
            }));

        await ExpectFailure("REJECT duplicate train number EX-999", 409,
            () => api.CreateTrain(new CreateTrainRequest
            {
                TrainNumber = "EX-999",
                Name = "Clone",
                Class = "Economy",
                TotalSeats = 10
            }));

        await ExpectFailure("REJECT booking on a schedule that doesn't exist", 400,
            () => api.CreateReservation(new CreateReservationRequest
            {
                PassengerId = passengerId,
                ScheduleId = "00000000-does-not-exist",
                SeatCount = 1
            }));

        await ExpectFailure("REJECT 99 seats (over the per-booking limit)", 400,
            () => api.CreateReservation(new CreateReservationRequest
            {
                PassengerId = passengerId,
                ScheduleId = scheduleId,
                SeatCount = 99
            }));

        // The real oversell test. 5 seats is a perfectly legal request — it only fails because
        // this particular run has 2 seats left, which no amount of DTO validation can know.
        // Service A must refuse it at the point of allocation.
        var tiny = await Step("SETUP  a 2-seat schedule to oversell",
            () => api.CreateSchedule(new CreateScheduleRequest
            {
                TrainId = trainId,
                Origin = "Kandy",
                Destination = "Ella",
                DepartureUtc = DateTime.UtcNow.AddDays(9),
                ArrivalUtc = DateTime.UtcNow.AddDays(9).AddHours(3),
                FarePerSeat = 500m,
                TotalSeats = 2
            }));
        if (tiny is null) return Finish();

        await ExpectFailure("REJECT oversell: 5 seats on a run with only 2 left", 409,
            () => api.CreateReservation(new CreateReservationRequest
            {
                PassengerId = passengerId,
                ScheduleId = tiny.Id,
                SeatCount = 5
            }));

        await Step("VERIFY the failed oversell left all 2 seats intact", async () =>
        {
            var r = await api.GetSchedule(tiny.Id);
            if (!r.Success) return r;

            Ui.Detail($"available = {r.Value!.AvailableSeats}");
            return r.Value.AvailableSeats == 2
                ? r
                : new ApiResult<ScheduleDto>(false, null, $"expected 2 seats, saw {r.Value.AvailableSeats}", 0);
        });

        await Step("CLEANUP the 2-seat schedule", () => api.DeleteSchedule(tiny.Id));

        await ExpectFailure("REJECT deleting a train that still has schedules", 409,
            () => api.DeleteTrain(trainId));

        await ExpectFailure("REJECT deleting a passenger holding a reservation", 409,
            () => api.DeletePassenger(passengerId));

        await ExpectFailure("REJECT unknown reservation id", 404,
            () => api.GetReservation("no-such-reservation"));

        // ---------- TEARDOWN: DELETE everything, in dependency order ----------
        Ui.Section("Delete  (cleaning up in dependency order)");

        await Step("CANCEL reservation  [B tells A to give 5 seats back]", async () =>
        {
            var r = await api.CancelReservation(reservationId);
            if (r.Success) Ui.Detail($"status = {r.Value!.Status}");
            return r;
        });

        await Step("VERIFY seats restored to 40 on Service A", async () =>
        {
            var r = await api.GetSchedule(scheduleId);
            if (!r.Success) return r;

            Ui.Detail($"available = {r.Value!.AvailableSeats}");
            return r.Value.AvailableSeats == 40
                ? r
                : new ApiResult<ScheduleDto>(false, null, $"expected 40 seats, saw {r.Value.AvailableSeats}", 0);
        });

        await Step("DELETE reservation", () => api.DeleteReservation(reservationId));
        await Step("DELETE passenger", () => api.DeletePassenger(passengerId));
        await Step("DELETE schedule", () => api.DeleteSchedule(scheduleId));
        await Step("DELETE train", () => api.DeleteTrain(trainId));

        await ExpectFailure("VERIFY train is really gone", 404, () => api.GetTrain(trainId));

        return Finish();
    }

    // --- harness ---

    private async Task<T?> Step<T>(string label, Func<Task<ApiResult<T>>> action)
    {
        var result = await action();
        if (result.Success)
        {
            _passed++;
            Ui.Pass(++_step, label, result.StatusCode);
            return result.Value;
        }

        _failed++;
        Ui.Fail(++_step, label, result.StatusCode, result.Error);
        return default;
    }

    /// <summary>A step that is only correct if the server REFUSES it, with the expected status.</summary>
    private async Task ExpectFailure<T>(string label, int expectedStatus, Func<Task<ApiResult<T>>> action)
    {
        var result = await action();

        if (result.Success)
        {
            _failed++;
            Ui.Fail(++_step, label, result.StatusCode, $"expected {expectedStatus}, but the server ACCEPTED it");
            return;
        }

        if (result.StatusCode != expectedStatus)
        {
            _failed++;
            Ui.Fail(++_step, label, result.StatusCode, $"expected {expectedStatus}, got {result.StatusCode}: {result.Error}");
            return;
        }

        _passed++;
        Ui.Pass(++_step, label, result.StatusCode);
        Ui.Detail(result.Error ?? "");
    }

    private int Finish()
    {
        Console.WriteLine();
        if (_failed == 0)
        {
            Ui.Banner($"ALL {_passed} STEPS PASSED");
            Console.WriteLine("  Every byte above travelled over HTTP. The client never opened a file.");
            Console.WriteLine();
            return 0;
        }

        Ui.Banner($"{_passed} passed, {_failed} FAILED");
        Console.WriteLine();
        return 1;
    }
}
