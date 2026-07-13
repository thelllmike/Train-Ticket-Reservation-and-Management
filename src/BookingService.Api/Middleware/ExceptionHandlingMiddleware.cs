using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using TrainReservation.Repository;

namespace BookingService.Api.Middleware;

/// <summary>
/// Last line of defence: turns any unhandled exception into an RFC 7807 ProblemDetails
/// response so a client never sees an HTML stack trace or an empty 500 body.
///
/// (Duplicated in TrainService by design — the two services are independently deployable
/// and must not share a runtime library that would couple their release cycles.)
/// </summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);

            var (status, title) = ex switch
            {
                DuplicateEntityException => (StatusCodes.Status409Conflict, "Conflict"),
                RepositoryException => (StatusCodes.Status500InternalServerError, "Storage failure"),
                _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.")
            };

            var problem = new ProblemDetails
            {
                Status = status,
                Title = title,
                Detail = ex is RepositoryException ? ex.Message : "See server logs for details.",
                Instance = context.Request.Path
            };

            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
        }
    }
}
