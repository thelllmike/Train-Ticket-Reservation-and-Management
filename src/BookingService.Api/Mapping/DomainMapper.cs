using TrainReservation.Contracts;
using TrainReservation.Domain;

namespace BookingService.Api.Mapping;

public static class DomainMapper
{
    public static PassengerDto ToDto(this Passenger p) => new(
        p.Id, p.FullName, p.Email, p.PhoneNumber, p.NationalId, p.RegisteredAtUtc);

    public static ReservationDto ToDto(this Reservation r) => new(
        r.Id, r.ReservationReference, r.PassengerId, r.ScheduleId, r.SeatCount,
        r.TotalFare, r.Status.ToString(), r.BookedAtUtc, r.CancelledAtUtc);

    public static Passenger ToDomain(this CreatePassengerRequest r) => new()
    {
        FullName = r.FullName.Trim(),
        Email = r.Email.Trim().ToLowerInvariant(),
        PhoneNumber = r.PhoneNumber.Trim(),
        NationalId = r.NationalId.Trim(),
        RegisteredAtUtc = DateTime.UtcNow
    };

    public static void ApplyTo(this UpdatePassengerRequest r, Passenger p)
    {
        p.FullName = r.FullName.Trim();
        p.Email = r.Email.Trim().ToLowerInvariant();
        p.PhoneNumber = r.PhoneNumber.Trim();
        p.NationalId = r.NationalId.Trim();
    }
}
