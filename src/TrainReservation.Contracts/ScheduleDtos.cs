using System.ComponentModel.DataAnnotations;

namespace TrainReservation.Contracts;

public record ScheduleDto(
    string Id,
    string TrainId,
    string Origin,
    string Destination,
    DateTime DepartureUtc,
    DateTime ArrivalUtc,
    decimal FarePerSeat,
    int TotalSeats,
    int AvailableSeats,
    bool IsCancelled);

public record CreateScheduleRequest : IValidatableObject
{
    [Required]
    public string TrainId { get; init; } = string.Empty;

    [Required, StringLength(60, MinimumLength = 2)]
    public string Origin { get; init; } = string.Empty;

    [Required, StringLength(60, MinimumLength = 2)]
    public string Destination { get; init; } = string.Empty;

    [Required]
    public DateTime DepartureUtc { get; init; }

    [Required]
    public DateTime ArrivalUtc { get; init; }

    [Range(0.01, 100000)]
    public decimal FarePerSeat { get; init; }

    [Range(1, 2000)]
    public int TotalSeats { get; init; }

    /// <summary>Cross-field rules that a single attribute cannot express.</summary>
    public IEnumerable<ValidationResult> Validate(ValidationContext _)
    {
        if (ArrivalUtc <= DepartureUtc)
            yield return new ValidationResult(
                "ArrivalUtc must be after DepartureUtc.", [nameof(ArrivalUtc)]);

        if (string.Equals(Origin.Trim(), Destination.Trim(), StringComparison.OrdinalIgnoreCase))
            yield return new ValidationResult(
                "Origin and Destination must differ.", [nameof(Destination)]);
    }
}

public record UpdateScheduleRequest : IValidatableObject
{
    [Required, StringLength(60, MinimumLength = 2)]
    public string Origin { get; init; } = string.Empty;

    [Required, StringLength(60, MinimumLength = 2)]
    public string Destination { get; init; } = string.Empty;

    [Required]
    public DateTime DepartureUtc { get; init; }

    [Required]
    public DateTime ArrivalUtc { get; init; }

    [Range(0.01, 100000)]
    public decimal FarePerSeat { get; init; }

    public bool IsCancelled { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext _)
    {
        if (ArrivalUtc <= DepartureUtc)
            yield return new ValidationResult(
                "ArrivalUtc must be after DepartureUtc.", [nameof(ArrivalUtc)]);

        if (string.Equals(Origin.Trim(), Destination.Trim(), StringComparison.OrdinalIgnoreCase))
            yield return new ValidationResult(
                "Origin and Destination must differ.", [nameof(Destination)]);
    }
}

/// <summary>Body for POST /api/schedules/{id}/reserve-seats and /release-seats.
/// This is the inter-service contract BookingService calls.</summary>
public record SeatChangeRequest
{
    [Range(1, 50)]
    public int SeatCount { get; init; }
}

/// <summary>Returned by reserve-seats so BookingService can price the booking
/// without trusting a fare the client supplied.</summary>
public record SeatChangeResult(
    string ScheduleId,
    int SeatCount,
    int AvailableSeats,
    decimal FarePerSeat,
    decimal TotalFare);
