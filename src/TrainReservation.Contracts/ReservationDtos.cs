using System.ComponentModel.DataAnnotations;

namespace TrainReservation.Contracts;

public record ReservationDto(
    string Id,
    string ReservationReference,
    string PassengerId,
    string ScheduleId,
    int SeatCount,
    decimal TotalFare,
    string Status,
    DateTime BookedAtUtc,
    DateTime? CancelledAtUtc);

public record CreateReservationRequest
{
    [Required]
    public string PassengerId { get; init; } = string.Empty;

    /// <summary>Belongs to TrainService. BookingService verifies it over HTTP before booking.</summary>
    [Required]
    public string ScheduleId { get; init; } = string.Empty;

    [Range(1, 10, ErrorMessage = "A single reservation may hold between 1 and 10 seats.")]
    public int SeatCount { get; init; }

    // Deliberately no TotalFare: the client must not be able to set its own price.
    // BookingService prices the booking from the fare TrainService reports.
}

public record UpdateReservationRequest
{
    /// <summary>Changing this makes BookingService reserve or release the delta against TrainService.</summary>
    [Range(1, 10, ErrorMessage = "A single reservation may hold between 1 and 10 seats.")]
    public int SeatCount { get; init; }
}

/// <summary>Reservation joined with the schedule pulled live from TrainService,
/// proving the two services are talking to each other.</summary>
public record ReservationDetailDto(
    ReservationDto Reservation,
    PassengerDto? Passenger,
    ScheduleDto? Schedule);
