using TrainReservation.Domain;
using TrainReservation.Repository;

namespace TrainService.Api.Services;

public record SeatAllocationOutcome(bool Success, Schedule? Schedule, string? Error, bool NotFound = false);

public interface ISeatAllocationService
{
    Task<SeatAllocationOutcome> ReserveAsync(string scheduleId, int seatCount, CancellationToken ct);
    Task<SeatAllocationOutcome> ReleaseAsync(string scheduleId, int seatCount, CancellationToken ct);
}

/// <summary>
/// Serialises seat changes across the whole service.
///
/// The repository locks each individual call, but reserving a seat is read-then-write:
/// two requests could both read AvailableSeats = 1, both pass the check, and both write 0 —
/// overselling the train. This gate makes the check-and-decrement one indivisible step.
///
/// (Registered as a singleton. In a multi-instance deployment this would move to a
/// database transaction or a distributed lock; the interface would not change.)
/// </summary>
public class SeatAllocationService(IRepository<Schedule> schedules, ILogger<SeatAllocationService> logger)
    : ISeatAllocationService
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<SeatAllocationOutcome> ReserveAsync(string scheduleId, int seatCount, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var schedule = await schedules.GetByIdAsync(scheduleId, ct);
            if (schedule is null)
                return new SeatAllocationOutcome(false, null, $"No schedule exists with id '{scheduleId}'.", NotFound: true);

            if (!schedule.TryReserveSeats(seatCount, out var error))
                return new SeatAllocationOutcome(false, schedule, error);

            await schedules.UpdateAsync(schedule, ct);
            logger.LogInformation("Reserved {Seats} seat(s) on schedule {ScheduleId}; {Remaining} remain",
                seatCount, scheduleId, schedule.AvailableSeats);

            return new SeatAllocationOutcome(true, schedule, null);
        }
        finally { Gate.Release(); }
    }

    public async Task<SeatAllocationOutcome> ReleaseAsync(string scheduleId, int seatCount, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            var schedule = await schedules.GetByIdAsync(scheduleId, ct);
            if (schedule is null)
                return new SeatAllocationOutcome(false, null, $"No schedule exists with id '{scheduleId}'.", NotFound: true);

            schedule.ReleaseSeats(seatCount);
            await schedules.UpdateAsync(schedule, ct);
            logger.LogInformation("Released {Seats} seat(s) on schedule {ScheduleId}; {Remaining} now free",
                seatCount, scheduleId, schedule.AvailableSeats);

            return new SeatAllocationOutcome(true, schedule, null);
        }
        finally { Gate.Release(); }
    }
}
