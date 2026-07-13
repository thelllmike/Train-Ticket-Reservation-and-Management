using TrainReservation.Contracts;
using TrainReservation.Domain;

namespace TrainService.Api.Mapping;

/// <summary>
/// The one place domain objects become DTOs. Controllers never return a domain type,
/// so storage-shaped fields (CreatedAtUtc, internal flags) can change without breaking clients.
/// </summary>
public static class DomainMapper
{
    public static TrainDto ToDto(this Train t) => new(
        t.Id, t.TrainNumber, t.Name, t.Class.ToString(), t.TotalSeats, t.IsActive);

    public static ScheduleDto ToDto(this Schedule s) => new(
        s.Id, s.TrainId, s.Origin, s.Destination, s.DepartureUtc, s.ArrivalUtc,
        s.FarePerSeat, s.TotalSeats, s.AvailableSeats, s.IsCancelled);

    public static Train ToDomain(this CreateTrainRequest r) => new()
    {
        TrainNumber = r.TrainNumber.Trim(),
        Name = r.Name.Trim(),
        Class = Enum.Parse<TrainClass>(r.Class, ignoreCase: true),
        TotalSeats = r.TotalSeats,
        IsActive = r.IsActive,
        CreatedAtUtc = DateTime.UtcNow
    };

    public static void ApplyTo(this UpdateTrainRequest r, Train t)
    {
        t.TrainNumber = r.TrainNumber.Trim();
        t.Name = r.Name.Trim();
        t.Class = Enum.Parse<TrainClass>(r.Class, ignoreCase: true);
        t.TotalSeats = r.TotalSeats;
        t.IsActive = r.IsActive;
    }

    public static Schedule ToDomain(this CreateScheduleRequest r) => new()
    {
        TrainId = r.TrainId,
        Origin = r.Origin.Trim(),
        Destination = r.Destination.Trim(),
        DepartureUtc = r.DepartureUtc,
        ArrivalUtc = r.ArrivalUtc,
        FarePerSeat = r.FarePerSeat,
        TotalSeats = r.TotalSeats,
        AvailableSeats = r.TotalSeats,
        IsCancelled = false
    };
}
