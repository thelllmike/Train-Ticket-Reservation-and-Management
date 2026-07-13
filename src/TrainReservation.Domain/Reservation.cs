using System.Xml.Serialization;

namespace TrainReservation.Domain;

/// <summary>
/// A booking of N seats on a schedule for a passenger. Owned by BookingService.
/// ScheduleId points at data owned by TrainService — there is no foreign key, only an HTTP call.
/// </summary>
[XmlRoot("Reservation")]
public class Reservation : IEntity
{
    [XmlAttribute("id")]
    public string Id { get; set; } = string.Empty;

    public string ReservationReference { get; set; } = string.Empty;
    public string PassengerId { get; set; } = string.Empty;

    /// <summary>Owned by TrainService; validated over REST, never joined in storage.</summary>
    public string ScheduleId { get; set; } = string.Empty;

    public int SeatCount { get; set; }
    public decimal TotalFare { get; set; }
    public ReservationStatus Status { get; set; } = ReservationStatus.Confirmed;
    public DateTime BookedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CancelledAtUtc { get; set; }
}

public enum ReservationStatus
{
    Confirmed = 0,
    Cancelled = 1
}
