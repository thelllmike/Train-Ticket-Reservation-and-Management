using BookingService.Api.Clients;
using BookingService.Api.Mapping;
using Microsoft.AspNetCore.Mvc;
using TrainReservation.Contracts;
using TrainReservation.Domain;
using TrainReservation.Repository;

namespace BookingService.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class ReservationsController(
    IRepository<Reservation> reservations,
    IRepository<Passenger> passengers,
    ITrainServiceClient trainService,
    ILogger<ReservationsController> logger) : ControllerBase
{
    /// <summary>List reservations, optionally filtered by passenger or schedule.</summary>
    [HttpGet]
    [ProducesResponseType<IEnumerable<ReservationDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<ReservationDto>>> GetAll(
        [FromQuery] string? passengerId,
        [FromQuery] string? scheduleId,
        CancellationToken ct)
    {
        var all = await reservations.GetAllAsync(ct);

        IEnumerable<Reservation> results = all;
        if (!string.IsNullOrWhiteSpace(passengerId))
            results = results.Where(r => r.PassengerId == passengerId);
        if (!string.IsNullOrWhiteSpace(scheduleId))
            results = results.Where(r => r.ScheduleId == scheduleId);

        return Ok(results.Select(r => r.ToDto()));
    }

    /// <summary>Get one reservation by id.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationDto>> GetById(string id, CancellationToken ct)
    {
        var reservation = await reservations.GetByIdAsync(id, ct);
        if (reservation is null) return NotFoundProblem(id);

        return Ok(reservation.ToDto());
    }

    /// <summary>
    /// Get a reservation together with its passenger (local) and its schedule (fetched live
    /// from TrainService over REST). Demonstrates cross-service composition.
    /// </summary>
    [HttpGet("{id}/detail")]
    [ProducesResponseType<ReservationDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReservationDetailDto>> GetDetail(string id, CancellationToken ct)
    {
        var reservation = await reservations.GetByIdAsync(id, ct);
        if (reservation is null) return NotFoundProblem(id);

        var passenger = await passengers.GetByIdAsync(reservation.PassengerId, ct);

        // Best-effort: if TrainService is down we still return what we own rather than failing outright.
        var schedule = await trainService.GetScheduleAsync(reservation.ScheduleId, ct);
        if (!schedule.Success)
            logger.LogWarning("Detail for {ReservationId} omits schedule: {Error}", id, schedule.Error);

        return Ok(new ReservationDetailDto(
            reservation.ToDto(),
            passenger?.ToDto(),
            schedule.Value));
    }

    /// <summary>
    /// Book seats. Seats are taken on TrainService first; only if that succeeds is the
    /// reservation written locally. If the local write then fails, the seats are handed back.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ReservationDto>> Create([FromBody] CreateReservationRequest request, CancellationToken ct)
    {
        if (!await passengers.ExistsAsync(request.PassengerId, ct))
            return BadRequest(Problem(StatusCodes.Status400BadRequest, "Unknown passenger",
                $"No passenger exists with id '{request.PassengerId}'."));

        // Take the seats from TrainService. This both validates the schedule and prices the booking —
        // we never let the caller tell us the fare.
        var seats = await trainService.ReserveSeatsAsync(request.ScheduleId, request.SeatCount, ct);
        if (!seats.Success)
            return MapRemoteFailure(seats, request.ScheduleId);

        var result = seats.Value!;
        var reservation = new Reservation
        {
            ReservationReference = GenerateReference(),
            PassengerId = request.PassengerId,
            ScheduleId = request.ScheduleId,
            SeatCount = request.SeatCount,
            TotalFare = result.TotalFare,
            Status = ReservationStatus.Confirmed,
            BookedAtUtc = DateTime.UtcNow
        };

        try
        {
            var created = await reservations.AddAsync(reservation, ct);
            logger.LogInformation("Reservation {Reference} booked {Seats} seat(s) on schedule {ScheduleId}",
                created.ReservationReference, created.SeatCount, created.ScheduleId);

            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created.ToDto());
        }
        catch (Exception ex)
        {
            // Compensating action: two services, no shared transaction. If we can't record the
            // booking, we must not leave those seats stranded as unsellable on TrainService.
            logger.LogError(ex, "Local write failed after reserving seats; releasing {Seats} back to schedule {ScheduleId}",
                request.SeatCount, request.ScheduleId);

            await trainService.ReleaseSeatsAsync(request.ScheduleId, request.SeatCount, CancellationToken.None);
            throw;
        }
    }

    /// <summary>
    /// Change the number of seats on a confirmed reservation. The difference is reserved from
    /// or released back to TrainService, and the fare is recalculated from TrainService's price.
    /// </summary>
    [HttpPut("{id}")]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ReservationDto>> Update(string id, [FromBody] UpdateReservationRequest request, CancellationToken ct)
    {
        var existing = await reservations.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        if (existing.Status == ReservationStatus.Cancelled)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Reservation is cancelled",
                "A cancelled reservation cannot be modified. Create a new one instead."));

        var delta = request.SeatCount - existing.SeatCount;

        if (delta == 0)
            return Ok(existing.ToDto());

        // Only move the difference, never the whole block: releasing all N then re-taking N
        // would briefly expose the seats to another booker.
        var seats = delta > 0
            ? await trainService.ReserveSeatsAsync(existing.ScheduleId, delta, ct)
            : await trainService.ReleaseSeatsAsync(existing.ScheduleId, -delta, ct);

        if (!seats.Success)
            return MapRemoteFailure(seats, existing.ScheduleId);

        existing.SeatCount = request.SeatCount;
        existing.TotalFare = seats.Value!.FarePerSeat * request.SeatCount;
        await reservations.UpdateAsync(existing, ct);

        logger.LogInformation("Reservation {Reference} resized to {Seats} seat(s)",
            existing.ReservationReference, existing.SeatCount);

        return Ok(existing.ToDto());
    }

    /// <summary>Cancel a reservation and give its seats back to the schedule. The record is kept for audit.</summary>
    [HttpPost("{id}/cancel")]
    [ProducesResponseType<ReservationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ReservationDto>> Cancel(string id, CancellationToken ct)
    {
        var existing = await reservations.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        if (existing.Status == ReservationStatus.Cancelled)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Already cancelled",
                "This reservation was already cancelled."));

        var released = await trainService.ReleaseSeatsAsync(existing.ScheduleId, existing.SeatCount, ct);
        if (released.IsUnavailable)
            // Refuse rather than mark it cancelled locally: that would permanently lose the seats.
            return MapRemoteFailure(released, existing.ScheduleId);

        existing.Status = ReservationStatus.Cancelled;
        existing.CancelledAtUtc = DateTime.UtcNow;
        await reservations.UpdateAsync(existing, ct);

        logger.LogInformation("Reservation {Reference} cancelled; {Seats} seat(s) returned",
            existing.ReservationReference, existing.SeatCount);

        return Ok(existing.ToDto());
    }

    /// <summary>Permanently delete a reservation, releasing its seats first if it was still confirmed.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        var existing = await reservations.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        if (existing.Status == ReservationStatus.Confirmed)
        {
            var released = await trainService.ReleaseSeatsAsync(existing.ScheduleId, existing.SeatCount, ct);
            if (released.IsUnavailable)
                return MapRemoteFailure(released, existing.ScheduleId);
        }

        await reservations.DeleteAsync(id, ct);
        logger.LogInformation("Deleted reservation {ReservationId}", id);

        return NoContent();
    }

    /// <summary>
    /// Translates a TrainService failure into the right status for OUR caller.
    /// A 404 from TrainService is not our caller's 404 — their reservation request was simply
    /// wrong, which is a 400. Unreachable becomes 503, not 500: nothing is broken, just absent.
    /// </summary>
    private ActionResult MapRemoteFailure<T>(RemoteResult<T> result, string scheduleId)
    {
        if (result.IsUnavailable)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                Problem(StatusCodes.Status503ServiceUnavailable, "TrainService unavailable", result.Error!));

        if (result.IsNotFound)
            return BadRequest(Problem(StatusCodes.Status400BadRequest, "Unknown schedule",
                $"No schedule exists with id '{scheduleId}'."));

        if (result.IsConflict)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Seats unavailable", result.Error!));

        return BadRequest(Problem(StatusCodes.Status400BadRequest, "Schedule rejected the request", result.Error!));
    }

    private static string GenerateReference() =>
        $"RES-{DateTime.UtcNow:yyMMdd}-{Guid.NewGuid().ToString()[..6].ToUpperInvariant()}";

    private ActionResult NotFoundProblem(string id) =>
        NotFound(Problem(StatusCodes.Status404NotFound, "Reservation not found",
            $"No reservation exists with id '{id}'."));

    private ProblemDetails Problem(int status, string title, string detail) => new()
    {
        Status = status,
        Title = title,
        Detail = detail,
        Instance = HttpContext.Request.Path
    };
}
