namespace DotNetBoilerplate.Application.Events;

public static class KafkaTopics
{
    public const string ProductEvents = "boilerplate.product.events";
}

public sealed record ProductEvent(
    string EventType,
    Guid ProductId,
    string Sku,
    string Name,
    decimal Price,
    string? CorrelationId,
    DateTime OccurredAtUtc);
