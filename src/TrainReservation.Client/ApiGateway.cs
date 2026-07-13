using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrainReservation.Contracts;

namespace TrainReservation.Client;

/// <summary>Outcome of an HTTP call, carrying the server's ProblemDetails message when it failed.</summary>
public record ApiResult<T>(bool Success, T? Value, string? Error, int StatusCode)
{
    public override string ToString() => Success ? "OK" : $"{StatusCode}: {Error}";
}

/// <summary>
/// The client's ENTIRE data layer. Note what is absent: no System.IO, no XmlSerializer,
/// no connection string, no reference to TrainReservation.Repository. The client cannot
/// touch the XML files even if it wanted to — it only knows how to speak HTTP.
/// </summary>
public class ApiGateway(string trainServiceUrl, string bookingServiceUrl)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _trains = new() { BaseAddress = new Uri(trainServiceUrl) };
    private readonly HttpClient _booking = new() { BaseAddress = new Uri(bookingServiceUrl) };

    // --- TrainService (Service A) ---

    public Task<ApiResult<List<TrainDto>>> GetTrains()
        => Send<List<TrainDto>>(_trains, HttpMethod.Get, "api/trains");

    public Task<ApiResult<TrainDto>> GetTrain(string id)
        => Send<TrainDto>(_trains, HttpMethod.Get, $"api/trains/{id}");

    public Task<ApiResult<TrainDto>> CreateTrain(CreateTrainRequest request)
        => Send<TrainDto>(_trains, HttpMethod.Post, "api/trains", request);

    public Task<ApiResult<TrainDto>> UpdateTrain(string id, UpdateTrainRequest request)
        => Send<TrainDto>(_trains, HttpMethod.Put, $"api/trains/{id}", request);

    public Task<ApiResult<bool>> DeleteTrain(string id)
        => SendNoContent(_trains, HttpMethod.Delete, $"api/trains/{id}");

    public Task<ApiResult<List<ScheduleDto>>> GetSchedules()
        => Send<List<ScheduleDto>>(_trains, HttpMethod.Get, "api/schedules");

    public Task<ApiResult<ScheduleDto>> GetSchedule(string id)
        => Send<ScheduleDto>(_trains, HttpMethod.Get, $"api/schedules/{id}");

    public Task<ApiResult<ScheduleDto>> CreateSchedule(CreateScheduleRequest request)
        => Send<ScheduleDto>(_trains, HttpMethod.Post, "api/schedules", request);

    public Task<ApiResult<ScheduleDto>> UpdateSchedule(string id, UpdateScheduleRequest request)
        => Send<ScheduleDto>(_trains, HttpMethod.Put, $"api/schedules/{id}", request);

    public Task<ApiResult<bool>> DeleteSchedule(string id)
        => SendNoContent(_trains, HttpMethod.Delete, $"api/schedules/{id}");

    // --- BookingService (Service B) ---

    public Task<ApiResult<List<PassengerDto>>> GetPassengers()
        => Send<List<PassengerDto>>(_booking, HttpMethod.Get, "api/passengers");

    public Task<ApiResult<PassengerDto>> GetPassenger(string id)
        => Send<PassengerDto>(_booking, HttpMethod.Get, $"api/passengers/{id}");

    public Task<ApiResult<PassengerDto>> CreatePassenger(CreatePassengerRequest request)
        => Send<PassengerDto>(_booking, HttpMethod.Post, "api/passengers", request);

    public Task<ApiResult<PassengerDto>> UpdatePassenger(string id, UpdatePassengerRequest request)
        => Send<PassengerDto>(_booking, HttpMethod.Put, $"api/passengers/{id}", request);

    public Task<ApiResult<bool>> DeletePassenger(string id)
        => SendNoContent(_booking, HttpMethod.Delete, $"api/passengers/{id}");

    public Task<ApiResult<List<ReservationDto>>> GetReservations()
        => Send<List<ReservationDto>>(_booking, HttpMethod.Get, "api/reservations");

    public Task<ApiResult<ReservationDto>> GetReservation(string id)
        => Send<ReservationDto>(_booking, HttpMethod.Get, $"api/reservations/{id}");

    public Task<ApiResult<ReservationDetailDto>> GetReservationDetail(string id)
        => Send<ReservationDetailDto>(_booking, HttpMethod.Get, $"api/reservations/{id}/detail");

    public Task<ApiResult<ReservationDto>> CreateReservation(CreateReservationRequest request)
        => Send<ReservationDto>(_booking, HttpMethod.Post, "api/reservations", request);

    public Task<ApiResult<ReservationDto>> UpdateReservation(string id, UpdateReservationRequest request)
        => Send<ReservationDto>(_booking, HttpMethod.Put, $"api/reservations/{id}", request);

    public Task<ApiResult<ReservationDto>> CancelReservation(string id)
        => Send<ReservationDto>(_booking, HttpMethod.Post, $"api/reservations/{id}/cancel");

    public Task<ApiResult<bool>> DeleteReservation(string id)
        => SendNoContent(_booking, HttpMethod.Delete, $"api/reservations/{id}");

    // --- plumbing ---

    private async Task<ApiResult<T>> Send<T>(HttpClient client, HttpMethod method, string path, object? body = null)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null) request.Content = JsonContent.Create(body, options: Json);

            using var response = await client.SendAsync(request);
            var status = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
                return new ApiResult<T>(false, default, await ReadError(response), status);

            var value = await response.Content.ReadFromJsonAsync<T>(Json);
            return new ApiResult<T>(true, value, null, status);
        }
        catch (HttpRequestException ex)
        {
            return new ApiResult<T>(false, default, $"Cannot reach {client.BaseAddress} ({ex.Message}). Is the service running?", 0);
        }
    }

    private async Task<ApiResult<bool>> SendNoContent(HttpClient client, HttpMethod method, string path)
    {
        try
        {
            using var request = new HttpRequestMessage(method, path);
            using var response = await client.SendAsync(request);
            var status = (int)response.StatusCode;

            return response.IsSuccessStatusCode
                ? new ApiResult<bool>(true, true, null, status)
                : new ApiResult<bool>(false, false, await ReadError(response), status);
        }
        catch (HttpRequestException ex)
        {
            return new ApiResult<bool>(false, false, $"Cannot reach {client.BaseAddress} ({ex.Message}). Is the service running?", 0);
        }
    }

    /// <summary>Unpacks ProblemDetails (and ValidationProblemDetails' per-field errors) into one readable line.</summary>
    private static async Task<string> ReadError(HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(raw)) return response.ReasonPhrase ?? "Request failed.";

        try
        {
            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                var fields = errors.EnumerateObject()
                    .Select(p => $"{p.Name}: {string.Join("; ", p.Value.EnumerateArray().Select(v => v.GetString()))}");
                return string.Join(" | ", fields);
            }

            if (root.TryGetProperty("detail", out var detail) && detail.GetString() is { } text)
                return text;

            if (root.TryGetProperty("title", out var title) && title.GetString() is { } titleText)
                return titleText;
        }
        catch (JsonException) { /* not JSON; show the raw body */ }

        return raw.Length > 200 ? raw[..200] : raw;
    }
}
