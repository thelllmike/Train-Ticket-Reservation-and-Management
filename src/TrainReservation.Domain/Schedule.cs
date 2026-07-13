using System.Xml.Serialization;

namespace TrainReservation.Domain;

/// <summary>
/// A single run of a train over a route on a given date. Owned by TrainService.
/// This is the entity BookingService reserves seats against over HTTP.
/// </summary>
[XmlRoot("Schedule")]
public class Schedule : IEntity
{
    [XmlAttribute("id")]
    public string Id { get; set; } = string.Empty;

    public string TrainId { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public DateTime DepartureUtc { get; set; }
    public DateTime ArrivalUtc { get; set; }
    public decimal FarePerSeat { get; set; }

    /// <summary>Seats offered on this run; may be fewer than the train's physical capacity.</summary>
    public int TotalSeats { get; set; }

    /// <summary>Decremented only via ReserveSeats/ReleaseSeats so the invariant stays in one place.</summary>
    public int AvailableSeats { get; set; }

    public bool IsCancelled { get; set; }

    public bool TryReserveSeats(int count, out string? error)
    {
        if (count <= 0)
        {
            error = "Seat count must be greater than zero.";
            return false;
        }
        if (IsCancelled)
        {
            error = "Schedule is cancelled.";
            return false;
        }
        if (count > AvailableSeats)
        {
            error = $"Only {AvailableSeats} seat(s) remain on this schedule.";
            return false;
        }

        AvailableSeats -= count;
        error = null;
        return true;
    }

    public void ReleaseSeats(int count)
    {
        if (count <= 0) return;
        AvailableSeats = Math.Min(TotalSeats, AvailableSeats + count);
    }
}
