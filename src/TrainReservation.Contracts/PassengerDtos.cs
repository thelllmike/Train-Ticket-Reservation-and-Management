using System.ComponentModel.DataAnnotations;

namespace TrainReservation.Contracts;

public record PassengerDto(
    string Id,
    string FullName,
    string Email,
    string PhoneNumber,
    string NationalId,
    DateTime RegisteredAtUtc);

public record CreatePassengerRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required, Phone]
    public string PhoneNumber { get; init; } = string.Empty;

    [Required, StringLength(20, MinimumLength = 5)]
    public string NationalId { get; init; } = string.Empty;
}

public record UpdatePassengerRequest
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string FullName { get; init; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required, Phone]
    public string PhoneNumber { get; init; } = string.Empty;

    [Required, StringLength(20, MinimumLength = 5)]
    public string NationalId { get; init; } = string.Empty;
}
