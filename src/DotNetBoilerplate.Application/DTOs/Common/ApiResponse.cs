namespace DotNetBoilerplate.Application.DTOs.Common;

public sealed record ApiResponse<T>
{
    public bool Success { get; init; } = true;
    public string Message { get; init; } = "OK";
    public T? Data { get; init; }
    public string? CorrelationId { get; init; }
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;

    public static ApiResponse<T> Ok(T data, string message = "OK", string? correlationId = null) =>
        new()
        {
            Success = true,
            Message = message,
            Data = data,
            CorrelationId = correlationId,
            TimestampUtc = DateTime.UtcNow
        };
}
