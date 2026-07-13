using Microsoft.AspNetCore.Mvc;
using TrainReservation.Contracts;
using TrainReservation.Domain;
using TrainReservation.Repository;
using TrainService.Api.Mapping;

namespace TrainService.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class TrainsController(
    IRepository<Train> trains,
    IRepository<Schedule> schedules,
    ILogger<TrainsController> logger) : ControllerBase
{
    /// <summary>List all trains.</summary>
    [HttpGet]
    [ProducesResponseType<IEnumerable<TrainDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<TrainDto>>> GetAll(CancellationToken ct)
    {
        var all = await trains.GetAllAsync(ct);
        return Ok(all.Select(t => t.ToDto()));
    }

    /// <summary>Get one train by id.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType<TrainDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TrainDto>> GetById(string id, CancellationToken ct)
    {
        var train = await trains.GetByIdAsync(id, ct);
        if (train is null) return NotFoundProblem(id);

        return Ok(train.ToDto());
    }

    /// <summary>Create a train.</summary>
    [HttpPost]
    [ProducesResponseType<TrainDto>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TrainDto>> Create([FromBody] CreateTrainRequest request, CancellationToken ct)
    {
        // Business rule that DataAnnotations can't see: train numbers are unique across the fleet.
        var clash = await trains.FindAsync(t => t.TrainNumber == request.TrainNumber.Trim(), ct);
        if (clash.Count > 0)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Duplicate train number",
                $"A train with number '{request.TrainNumber}' already exists."));

        var created = await trains.AddAsync(request.ToDomain(), ct);
        logger.LogInformation("Created train {TrainId} ({TrainNumber})", created.Id, created.TrainNumber);

        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created.ToDto());
    }

    /// <summary>Replace a train.</summary>
    [HttpPut("{id}")]
    [ProducesResponseType<TrainDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TrainDto>> Update(string id, [FromBody] UpdateTrainRequest request, CancellationToken ct)
    {
        var existing = await trains.GetByIdAsync(id, ct);
        if (existing is null) return NotFoundProblem(id);

        var clash = await trains.FindAsync(t => t.TrainNumber == request.TrainNumber.Trim() && t.Id != id, ct);
        if (clash.Count > 0)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Duplicate train number",
                $"Another train already uses number '{request.TrainNumber}'."));

        request.ApplyTo(existing);
        await trains.UpdateAsync(existing, ct);

        return Ok(existing.ToDto());
    }

    /// <summary>Delete a train. Refused while schedules still reference it.</summary>
    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string id, CancellationToken ct)
    {
        if (!await trains.ExistsAsync(id, ct)) return NotFoundProblem(id);

        // Referential integrity is ours to enforce: XML files have no foreign keys.
        var dependents = await schedules.FindAsync(s => s.TrainId == id, ct);
        if (dependents.Count > 0)
            return Conflict(Problem(StatusCodes.Status409Conflict, "Train is in use",
                $"Cannot delete: {dependents.Count} schedule(s) still reference this train."));

        await trains.DeleteAsync(id, ct);
        logger.LogInformation("Deleted train {TrainId}", id);

        return NoContent();
    }

    private ActionResult NotFoundProblem(string id) =>
        NotFound(Problem(StatusCodes.Status404NotFound, "Train not found",
            $"No train exists with id '{id}'."));

    private ProblemDetails Problem(int status, string title, string detail) => new()
    {
        Status = status,
        Title = title,
        Detail = detail,
        Instance = HttpContext.Request.Path
    };
}
