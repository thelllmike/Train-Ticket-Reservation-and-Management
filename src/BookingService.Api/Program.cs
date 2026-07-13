using System.Text.Json.Serialization;
using BookingService.Api.Clients;
using BookingService.Api.Middleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using TrainReservation.Domain;
using TrainReservation.Repository;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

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
        Title = "BookingService API",
        Version = "v1",
        Description = "Service B — owns Passengers and Reservations. Calls TrainService over REST for seats."
    });
});

// SERVICE B's OWN STORE — a different directory from TrainService's, simulating a separate machine.
var dataDirectory = builder.Configuration["Storage:DataDirectory"] ?? "App_Data";
builder.Services.AddXmlRepository<Passenger>(dataDirectory);
builder.Services.AddXmlRepository<Reservation>(dataDirectory);

// The typed client is the ONLY way this service reaches train data. There is no
// repository for Train or Schedule here, so there is nothing to accidentally read from disk.
var trainServiceUrl = builder.Configuration["Services:TrainService:BaseUrl"] ?? "http://localhost:5001";
builder.Services.AddHttpClient<ITrainServiceClient, TrainServiceClient>(client =>
{
    client.BaseAddress = new Uri(trainServiceUrl);
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "BookingService v1");
    c.RoutePrefix = "swagger";
});

app.MapControllers();

app.MapGet("/", () => Results.Redirect("/swagger"))
   .ExcludeFromDescription();

app.MapGet("/health", () => Results.Ok(new
{
    service = "BookingService",
    status = "healthy",
    dependsOn = trainServiceUrl
})).WithTags("Health");

app.Run();
