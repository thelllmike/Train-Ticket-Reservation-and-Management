using System.ComponentModel.DataAnnotations;

namespace TrainReservation.Contracts;

/// <summary>What the API returns. Note it does NOT expose CreatedAtUtc-style storage concerns by accident —
/// every field here is a deliberate part of the public contract.</summary>
public record TrainDto(
    string Id,
    string TrainNumber,
    string Name,
    string Class,
    int TotalSeats,
    bool IsActive);

public record CreateTrainRequest
{
    [Required, RegularExpression("^[A-Z]{2}-[0-9]{3,4}$",
        ErrorMessage = "TrainNumber must look like 'EX-101' (two capitals, dash, 3-4 digits).")]
    public string TrainNumber { get; init; } = string.Empty;

    [Required, StringLength(80, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [RegularExpression("^(Economy|Business|FirstClass|Sleeper)$",
        ErrorMessage = "Class must be one of: Economy, Business, FirstClass, Sleeper.")]
    public string Class { get; init; } = "Economy";

    [Range(1, 2000)]
    public int TotalSeats { get; init; }

    public bool IsActive { get; init; } = true;
}

public record UpdateTrainRequest
{
    [Required, RegularExpression("^[A-Z]{2}-[0-9]{3,4}$",
        ErrorMessage = "TrainNumber must look like 'EX-101' (two capitals, dash, 3-4 digits).")]
    public string TrainNumber { get; init; } = string.Empty;

    [Required, StringLength(80, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [Required]
    [RegularExpression("^(Economy|Business|FirstClass|Sleeper)$",
        ErrorMessage = "Class must be one of: Economy, Business, FirstClass, Sleeper.")]
    public string Class { get; init; } = "Economy";

    [Range(1, 2000)]
    public int TotalSeats { get; init; }

    public bool IsActive { get; init; } = true;
}
