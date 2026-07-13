using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrainReservation.Contracts;

namespace BookingService.Api.Clients;

/// <summary>
/// The result of calling another service. Deliberately models the three ways a remote
/// call fails — "not found", "refused", "couldn't reach it" — because they map to
/// three different responses BookingService must give its own caller.
/// </summary>
public record RemoteResult<T>(
    bool Success,
    T? Value = default,
    HttpStatusCode? StatusCode = null,
    string? Error = null)
{
    public bool IsNotFound => StatusCode == HttpStatusCode.NotFound;
    public bool IsConflict => StatusCode == HttpStatusCode.Conflict;

    /// <summary>True when TrainService could not be reached at all (down, wrong port, timeout).</summary>
    public bool IsUnavailable => StatusCode is null;
}

public interface ITrainServiceClient
{
    Task<RemoteResult<ScheduleDto>> GetScheduleAsync(string scheduleId, CancellationToken ct = default);
    Task<RemoteResult<SeatChangeResult>> ReserveSeatsAsync(string scheduleId, int seatCount, CancellationToken ct = default);
    Task<RemoteResult<SeatChangeResult>> ReleaseSeatsAsync(string scheduleId, int seatCount, CancellationToken ct = default);
}

/// <summary>
/// BookingService's ONLY route to train data. There is no shared database and no shared
/// XML file — if TrainService is down, this service cannot invent schedule data, and says so (503).
/// </summary>
public class TrainServiceClient(HttpClient http, ILogger<TrainServiceClient> logger) : ITrainServiceClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public Task<RemoteResult<ScheduleDto>> GetScheduleAsync(string scheduleId, CancellationToken ct = default)
        => SendAsync<ScheduleDto>(HttpMethod.Get, $"api/schedules/{scheduleId}", null, ct);

    public Task<RemoteResult<SeatChangeResult>> ReserveSeatsAsync(string scheduleId, int seatCount, CancellationToken ct = default)
        => SendAsync<SeatChangeResult>(HttpMethod.Post, $"api/schedules/{scheduleId}/reserve-seats",
            new SeatChangeRequest { SeatCount = seatCount }, ct);

    public Task<RemoteResult<SeatChangeResult>> ReleaseSeatsAsync(string scheduleId, int seatCount, CancellationToken ct = default)
        => SendAsync<SeatChangeResult>(HttpMethod.Post, $"api/schedules/{scheduleId}/release-seats",
            new SeatChangeRequest { SeatCount = seatCount }, ct);

    private async Task<RemoteResult<T>> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
                request.Content = JsonContent.Create(body, options: JsonOptions);

            using var response = await http.SendAsync(request, ct);

            if (response.IsSuccessStatusCode)
            {
                var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
                return new RemoteResult<T>(true, value, response.StatusCode);
            }

            // TrainService speaks ProblemDetails; surface its explanation rather than a generic message.
            var detail = await ReadProblemDetailAsync(response, ct);
            logger.LogWarning("TrainService {Method} {Path} returned {Status}: {Detail}",
                method, path, (int)response.StatusCode, detail);

            return new RemoteResult<T>(false, default, response.StatusCode, detail);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogError(ex, "TrainService unreachable for {Method} {Path}", method, path);
            return new RemoteResult<T>(false, default, null,
                "TrainService is unreachable. Start it on its configured port and retry.");
        }
    }

    private static async Task<string> ReadProblemDetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.GetString() is { } text)
                return text;
            if (doc.RootElement.TryGetProperty("title", out var title) && title.GetString() is { } titleText)
                return titleText;
        }
        catch (JsonException) { /* not a problem+json body; fall through */ }

        return $"TrainService responded {(int)response.StatusCode}.";
    }
}
