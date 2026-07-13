using System.Xml.Serialization;

namespace TrainReservation.Domain;

/// <summary>Rolling stock. Owned by TrainService.</summary>
[XmlRoot("Train")]
public class Train : IEntity
{
    [XmlAttribute("id")]
    public string Id { get; set; } = string.Empty;

    public string TrainNumber { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public TrainClass Class { get; set; }
    public int TotalSeats { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public enum TrainClass
{
    Economy = 0,
    Business = 1,
    FirstClass = 2,
    Sleeper = 3
}
