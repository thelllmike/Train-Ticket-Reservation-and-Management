using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using TrainReservation.Domain;
using TrainReservation.Repository;
using TrainService.Api.Middleware;
using TrainService.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Turn model-binding/DataAnnotations failures into a ProblemDetails 400 that names the offending fields.
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more validation errors occurred.",
            Instance = context.HttpContext.Request.Path
        };
        return new BadRequestObjectResult(problem) { ContentTypes = { "application/problem+json" } };
    };
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "TrainService API",
        Version = "v1",
        Description = "Service A — owns Trains and Schedules. The only way to read or change that data."
    });
});

// SERVICE A's OWN STORE. BookingService cannot see these files; it must come through the REST API above.
var dataDirectory = builder.Configuration["Storage:DataDirectory"] ?? "App_Data";
builder.Services.AddXmlRepository<Train>(dataDirectory);
builder.Services.AddXmlRepository<Schedule>(dataDirectory);

builder.Services.AddSingleton<ISeatAllocationService, SeatAllocationService>();

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "TrainService v1");
    c.RoutePrefix = "swagger";
});

app.MapControllers();

app.MapGet("/", () => Results.Redirect("/swagger"))
   .ExcludeFromDescription();

app.MapGet("/health", () => Results.Ok(new { service = "TrainService", status = "healthy" }))
   .WithTags("Health");

await SeedData.EnsureSeededAsync(app.Services);

app.Run();

/// <summary>
/// Gives a fresh clone something to look at on first run. Only writes when the store is empty.
/// </summary>
internal static class SeedData
{
    public static async Task EnsureSeededAsync(IServiceProvider services)
    {
        var trains = services.GetRequiredService<IRepository<Train>>();
        var schedules = services.GetRequiredService<IRepository<Schedule>>();

        if ((await trains.GetAllAsync()).Count > 0) return;

        var express = await trains.AddAsync(new Train
        {
            TrainNumber = "EX-101",
            Name = "Coastal Express",
            Class = TrainClass.Business,
            TotalSeats = 240,
            IsActive = true
        });

        var night = await trains.AddAsync(new Train
        {
            TrainNumber = "NT-220",
            Name = "Highland Night Rider",
            Class = TrainClass.Sleeper,
            TotalSeats = 120,
            IsActive = true
        });

        await schedules.AddAsync(new Schedule
        {
            TrainId = express.Id,
            Origin = "Colombo",
            Destination = "Galle",
            DepartureUtc = DateTime.UtcNow.AddDays(1).Date.AddHours(6),
            ArrivalUtc = DateTime.UtcNow.AddDays(1).Date.AddHours(8).AddMinutes(30),
            FarePerSeat = 1500m,
            TotalSeats = 240,
            AvailableSeats = 240
        });

        await schedules.AddAsync(new Schedule
        {
            TrainId = night.Id,
            Origin = "Colombo",
            Destination = "Kandy",
            DepartureUtc = DateTime.UtcNow.AddDays(2).Date.AddHours(22),
            ArrivalUtc = DateTime.UtcNow.AddDays(3).Date.AddHours(4),
            FarePerSeat = 2750m,
            TotalSeats = 120,
            AvailableSeats = 120
        });
    }
}
