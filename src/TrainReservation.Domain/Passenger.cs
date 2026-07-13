using System.Xml.Serialization;

namespace TrainReservation.Domain;

/// <summary>A person who can hold reservations. Owned by BookingService.</summary>
[XmlRoot("Passenger")]
public class Passenger : IEntity
{
    [XmlAttribute("id")]
    public string Id { get; set; } = string.Empty;

    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string NationalId { get; set; } = string.Empty;
    public DateTime RegisteredAtUtc { get; set; } = DateTime.UtcNow;
}
