using DotNetBoilerplate.Domain.Entities;

namespace DotNetBoilerplate.Domain.Interfaces;

public interface ICacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default);
    Task SetAsync<T>(string key, T value, TimeSpan? absoluteExpiration = null, CancellationToken cancellationToken = default);
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}

public interface IMessageProducer
{
    Task PublishAsync<T>(
        string topic,
        string key,
        T message,
        IDictionary<string, string>? headers = null,
        CancellationToken cancellationToken = default);
}

public interface ITokenService
{
    (string Token, DateTime ExpiresAtUtc) GenerateAccessToken(User user);
    RefreshToken GenerateRefreshToken(Guid userId);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string passwordHash);
}

public interface ICurrentUserService
{
    Guid? UserId { get; }
    string? Email { get; }
    string? Role { get; }
    string? CorrelationId { get; }
    bool IsAuthenticated { get; }
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}

public interface IAppMetrics
{
    void RecordProductCreated();
    void RecordProductUpdated();
    void RecordProductDeleted();
    void RecordCacheHit(string cacheKeyPrefix);
    void RecordCacheMiss(string cacheKeyPrefix);
    void RecordKafkaMessagePublished(string topic);
    void RecordExternalApiCall(string target, bool success, double durationMs);
}
