using Microsoft.AspNetCore.Mvc;
using TrainReservation.Contracts;
using TrainReservation.Domain;
using TrainReservation.Repository;
using TrainService.Api.Mapping;
using TrainService.Api.Services;

namespace TrainService.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class SchedulesController(
    IRepository<Schedule> schedules,
    IRepository<Train> trains,
    ISeatAllocationService seatAllocation,
    ILogger<SchedulesController> logger) : ControllerBase
{
    /// <summary>List schedules, optionally filtered by route.</summary>
    [HttpGet]
    [ProducesResponseType<IEnumerable<ScheduleDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<ScheduleDto>>> GetAll(
        [FromQuery] string? origin,
        [FromQuery] string? destination,
        CancellationToken ct)
    {
        var all = await schedules.GetAllAsync(ct);

        IEnumerable<Schedule> results = all;
        if (!string.IsNullOrWhiteSpace(origin))
            results = results.Where(s => s.Origin.Equals(origin.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(destination))
            results = results.Where(s => s.Destination.Equals(destination.Trim(), StringComparison.OrdinalIgnoreCase));

        return Ok(results.Select(s => s.ToDto()));
    }

    /// <summary>Get one schedule by id. BookingService calls this to validate a booking.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<ScheduleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ScheduleDto>> GetById(string id, CancellationToken ct)
    {
        var schedule = await schedules.GetByIdAsync(id, ct);
        if (schedule is null) return NotFoundProblem(id);

        return Ok(schedule.ToDto());
    }

    /// <summary>Create a schedule for an existing train.</summary>
    [HttpPost]
    [ProducesResponseType<ScheduleDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ScheduleDto>> Create([FromBody] CreateScheduleRequest request, CancellationToken ct)
    {
        var train = await trains.GetByIdAsync(request.TrainId, ct);
        if (train is null)
            return BadRequest(Problem(StatusCodes.Status400BadRequest, "Unknown train",
                $"No train exists with id '{request.TrainId}'."));

        if (request.TotalSeats > train.TotalSeats)
            return BadRequest(Problem(StatusCodes.Status400BadRequest, "Seat count exceeds capacity",
                $"Train '{train.TrainNumber}' seats {train.TotalSeats}; the schedule asks for {request.TotalSeats}."));

        if (request.DepartureUtc < DateTime.UtcNow)
            return BadRequest(Problem(StatusCodes.Status400BadRequest, "Departure is in the past",
                "DepartureUtc must be in the future."));

        var created = await schedules.AddAsync(request.ToDomain(), ct);
        logger.LogInformation("Created schedule {ScheduleId} for train {TrainId}", created.Id, created.TrainId);

        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created.ToDto());
    }

    /// <summary>Update a schedule's route, timing, fare or cancellation flag.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType<ScheduleDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ScheduleDto>> Update(string id, [FromBody] UpdateScheduleRequest request, CancellationToken ct)
    {
        var existing = await schedules.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        existing.Origin = request.Origin.Trim();
        existing.Destination = request.Destination.Trim();
        existing.DepartureUtc = request.DepartureUtc;
        existing.ArrivalUtc = request.ArrivalUtc;
        existing.FarePerSeat = request.FarePerSeat;
        existing.IsCancelled = request.IsCancelled;
        // TotalSeats/AvailableSeats are intentionally not settable here — seat counts change
        // only through reserve-seats/release-seats, so the availability invariant stays intact.

        await schedules.UpdateAsync(existing, ct);
        return Ok(existing.ToDto());
    }

    /// <summary>Delete a schedule. Refused once seats have been booked on it.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var existing = await schedules.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        if (existing.AvailableSeats < existing.TotalSeats)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Schedule has bookings",
                $"{existing.TotalSeats - existing.AvailableSeats} seat(s) are booked. Cancel the reservations first, " +
                "or PUT IsCancelled=true to withdraw the schedule."));

        await schedules.DeleteAsync(id, ct);
        logger.LogInformation("Deleted schedule {ScheduleId}", id);

        return NoContent();
    }

    // --- inter-service endpoints: called by BookingService, not normally by end users ---

    /// <summary>Atomically take seats off this schedule. Returns the fare so the caller need not be trusted to price it.</summary>
    [HttpPost("{id}/reserve-seats")]
    [ProducesResponseType<SeatChangeResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SeatChangeResult>> ReserveSeats(
        string id, [FromBody] SeatChangeRequest request, CancellationToken ct)
    {
        var outcome = await seatAllocation.ReserveAsync(id, request.SeatCount, ct);

        if (outcome.NotFound) return NotFoundProblem(id);

        if (!outcome.Success)
            // 409, not 400: the request is well-formed, the resource just can't satisfy it right now.
            return Conflict(Problem(StatusCodes.Status409Conflict, "Seats unavailable", outcome.Error!));

        var s = outcome.Schedule!;
        return Ok(new SeatChangeResult(s.Id, request.SeatCount, s.AvailableSeats,
            s.FarePerSeat, s.FarePerSeat * request.SeatCount));
    }

    /// <summary>Atomically give seats back (called when a reservation is cancelled or shrunk).</summary>
    [HttpPost("{id}/release-seats")]
    [ProducesResponseType<SeatChangeResult>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SeatChangeResult>> ReleaseSeats(
        string id, [FromBody] SeatChangeRequest request, CancellationToken ct)
    {
        var outcome = await seatAllocation.ReleaseAsync(id, request.SeatCount, ct);

        if (outcome.NotFound) return NotFoundProblem(id);

        var s = outcome.Schedule!;
        return Ok(new SeatChangeResult(s.Id, request.SeatCount, s.AvailableSeats,
            s.FarePerSeat, s.FarePerSeat * request.SeatCount));
    }

    private ActionResult NotFoundProblem(string id) =>
        NotFound(Problem(StatusCodes.Status404NotFound, "Schedule not found",
            $"No schedule exists with id '{id}'."));

    private ProblemDetails Problem(int status, string title, string detail) => new()
    {
        Status = status,
        Title = title,
        Detail = detail,
        Instance = HttpContext.Request.Path
    };
}
