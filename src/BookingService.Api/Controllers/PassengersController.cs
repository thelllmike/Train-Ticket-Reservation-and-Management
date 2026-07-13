using BookingService.Api.Mapping;
using Microsoft.AspNetCore.Mvc;
using TrainReservation.Contracts;
using TrainReservation.Domain;
using TrainReservation.Repository;

namespace BookingService.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class PassengersController(
    IRepository<Passenger> passengers,
    IRepository<Reservation> reservations,
    ILogger<PassengersController> logger) : ControllerBase
{
    /// <summary>List all passengers.</summary>
    [HttpGet]
    [ProducesResponseType<IEnumerable<PassengerDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<PassengerDto>>> GetAll(CancellationToken ct)
    {
        var all = await passengers.GetAllAsync(ct);
        return Ok(all.Select(p => p.ToDto()));
    }

    /// <summary>Get one passenger by id.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<PassengerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PassengerDto>> GetById(string id, CancellationToken ct)
    {
        var passenger = await passengers.GetByIdAsync(id, ct);
        if (passenger is null) return NotFoundProblem(id);

        return Ok(passenger.ToDto());
    }

    /// <summary>Register a passenger.</summary>
    [HttpPost]
    [ProducesResponseType<PassengerDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PassengerDto>> Create([FromBody] CreatePassengerRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var existing = await passengers.FindAsync(p => p.Email == email, ct);
        if (existing.Count > 0)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Duplicate email",
                $"A passenger is already registered with '{request.Email}'."));

        var created = await passengers.AddAsync(request.ToDomain(), ct);
        logger.LogInformation("Registered passenger {PassengerId}", created.Id);

        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created.ToDto());
    }

    /// <summary>Update a passenger's details.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType<PassengerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PassengerDto>> Update(string id, [FromBody] UpdatePassengerRequest request, CancellationToken ct)
    {
        var existing = await passengers.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        var email = request.Email.Trim().ToLowerInvariant();
        var clash = await passengers.FindAsync(p => p.Email == email && p.Id != id, ct);
        if (clash.Count > 0)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Duplicate email",
                $"Another passenger already uses '{request.Email}'."));

        request.ApplyTo(existing);
        await passengers.UpdateAsync(existing, ct);

        return Ok(existing.ToDto());
    }

    /// <summary>Delete a passenger. Refused while they hold confirmed reservations.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        if (!await passengers.ExistsAsync(id, ct)) return NotFoundProblem(id);

        var active = await reservations.FindAsync(
            r => r.PassengerId == id && r.Status == ReservationStatus.Confirmed, ct);

        if (active.Count > 0)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Passenger has active reservations",
                $"Cannot delete: {active.Count} confirmed reservation(s) exist. Cancel them first."));

        await passengers.DeleteAsync(id, ct);
        logger.LogInformation("Deleted passenger {PassengerId}", id);

        return NoContent();
    }

    private ActionResult NotFoundProblem(string id) =>
        NotFound(Problem(StatusCodes.Status404NotFound, "Passenger not found",
            $"No passenger exists with id '{id}'."));

    private ProblemDetails Problem(int status, string title, string detail) => new()
    {
        Status = status,
        Title = title,
        Detail = detail,
        Instance = HttpContext.Request.Path
    };
}
