using System.Text.Json;
using DotNetBoilerplate.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace DotNetBoilerplate.Api.Middleware;

public sealed class GlobalExceptionMiddleware
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var correlationId = context.Items[CorrelationIdMiddleware.ItemKey]?.ToString() ?? context.TraceIdentifier;

        ProblemDetails problem;
        int statusCode;

        switch (exception)
        {
            case ValidationException validationEx:
                statusCode = validationEx.StatusCode;
                problem = new ValidationProblemDetails(validationEx.Errors)
                {
                    Type = "https://httpstatuses.com/400",
                    Title = "Validation Failed",
                    Status = statusCode,
                    Detail = validationEx.Message,
                    Instance = context.Request.Path
                };
                problem.Extensions["errorCode"] = validationEx.ErrorCode;
                _logger.LogWarning("Validation failed on {Path}: {Message}", context.Request.Path, validationEx.Message);
                break;

            case AppException appEx:
                statusCode = appEx.StatusCode;
                problem = new ProblemDetails
                {
                    Type = $"https://httpstatuses.com/{statusCode}",
                    Title = appEx.ErrorCode,
                    Status = statusCode,
                    Detail = appEx.Message,
                    Instance = context.Request.Path
                };
                problem.Extensions["errorCode"] = appEx.ErrorCode;
                _logger.LogWarning("Application error ({ErrorCode}) on {Path}: {Message}", appEx.ErrorCode, context.Request.Path, appEx.Message);
                break;

            default:
                statusCode = StatusCodes.Status500InternalServerError;
                problem = new ProblemDetails
                {
                    Type = "https://httpstatuses.com/500",
                    Title = "Internal Server Error",
                    Status = statusCode,
                    Detail = _environment.IsDevelopment()
                        ? exception.Message
                        : "An unexpected error occurred. Please contact support with the correlationId.",
                    Instance = context.Request.Path
                };
                problem.Extensions["errorCode"] = "INTERNAL_SERVER_ERROR";
                _logger.LogError(exception, "Unhandled exception on {Path} (CorrelationId={CorrelationId})", context.Request.Path, correlationId);
                break;
        }

        problem.Extensions["correlationId"] = correlationId;
        problem.Extensions["timestampUtc"] = DateTime.UtcNow;

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(problem, SerializerOptions));
    }
}
