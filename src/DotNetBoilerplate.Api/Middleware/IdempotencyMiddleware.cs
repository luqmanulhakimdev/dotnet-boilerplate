using System.Text;
using DotNetBoilerplate.Application.Common.Helpers;
using DotNetBoilerplate.Domain.Exceptions;
using DotNetBoilerplate.Domain.Interfaces;

namespace DotNetBoilerplate.Api.Middleware;

public sealed class IdempotencyMiddleware
{
    public const string HeaderName = "Idempotency-Key";
    private static readonly TimeSpan RecordTtl = TimeSpan.FromHours(24);
    private static readonly HashSet<string> SupportedMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Post,
        HttpMethods.Put,
        HttpMethods.Patch
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<IdempotencyMiddleware> _logger;

    public IdempotencyMiddleware(RequestDelegate next, ILogger<IdempotencyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ICacheService cacheService)
    {
        if (!SupportedMethods.Contains(context.Request.Method) ||
            !context.Request.Headers.TryGetValue(HeaderName, out var keyValues) ||
            string.IsNullOrWhiteSpace(keyValues))
        {
            await _next(context);
            return;
        }

        var idempotencyKey = keyValues.ToString().Trim();
        var requestPath = context.Request.Path.Value ?? "/";
        var cacheKey = $"idempotency:{context.Request.Method}:{requestPath}:{idempotencyKey}";

        context.Request.EnableBuffering();
        string requestBody;
        using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8, leaveOpen: true))
        {
            requestBody = await reader.ReadToEndAsync();
            context.Request.Body.Position = 0;
        }

        var requestHash = HashHelper.ComputeSha256($"{context.Request.Method}:{requestPath}:{requestBody}");

        var cached = await cacheService.GetAsync<CachedIdempotentResponse>(cacheKey, context.RequestAborted);
        if (cached is not null)
        {
            if (!string.Equals(cached.RequestHash, requestHash, StringComparison.Ordinal))
            {
                throw new ConflictException(
                    "The provided Idempotency-Key was already used with a different request payload.",
                    "IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD");
            }

            _logger.LogInformation("Replaying idempotent response for key {IdempotencyKey} on {Path}", idempotencyKey, requestPath);
            context.Response.StatusCode = cached.StatusCode;
            context.Response.ContentType = cached.ContentType;
            context.Response.Headers["X-Idempotent-Replayed"] = "true";
            await context.Response.WriteAsync(cached.Body, context.RequestAborted);
            return;
        }

        var originalBodyStream = context.Response.Body;
        await using var bufferStream = new MemoryStream();
        context.Response.Body = bufferStream;

        try
        {
            await _next(context);

            bufferStream.Position = 0;
            var responseBody = await new StreamReader(bufferStream, Encoding.UTF8).ReadToEndAsync();

            if (context.Response.StatusCode is >= 200 and < 300)
            {
                var entry = new CachedIdempotentResponse(
                    requestHash,
                    context.Response.StatusCode,
                    context.Response.ContentType ?? "application/json; charset=utf-8",
                    responseBody);

                await cacheService.SetAsync(cacheKey, entry, RecordTtl, context.RequestAborted);
            }

            bufferStream.Position = 0;
            await bufferStream.CopyToAsync(originalBodyStream, context.RequestAborted);
        }
        finally
        {
            context.Response.Body = originalBodyStream;
        }
    }

    public sealed record CachedIdempotentResponse(
        string RequestHash,
        int StatusCode,
        string ContentType,
        string Body);
}
