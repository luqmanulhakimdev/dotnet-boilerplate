using DotNetBoilerplate.Domain.Interfaces;
using DotNetBoilerplate.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Quartz;

namespace DotNetBoilerplate.Infrastructure.Jobs;

public sealed class QuartzSettings
{
    public const string SectionName = "Quartz";
    public bool Enabled { get; set; } = true;
    public string CleanupExpiredTokensCron { get; set; } = "0 0 * * * ?"; // Every hour
    public string HeartbeatCron { get; set; } = "0 */5 * * * ?";          // Every 5 minutes
}

[DisallowConcurrentExecution]
public sealed class CleanupExpiredTokensJob : IJob
{
    private readonly IUserRepository _userRepository;
    private readonly ApplicationDbContext _dbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<CleanupExpiredTokensJob> _logger;

    public CleanupExpiredTokensJob(
        IUserRepository userRepository,
        ApplicationDbContext dbContext,
        IDateTimeProvider dateTimeProvider,
        ILogger<CleanupExpiredTokensJob> logger)
    {
        _userRepository = userRepository;
        _dbContext = dbContext;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    public async Task Execute(IJobExecutionContext context)
    {
        var utcNow = _dateTimeProvider.UtcNow;
        var deletedTokens = await _userRepository.DeleteExpiredRefreshTokensAsync(utcNow, context.CancellationToken);

        var expiredIdempotencyRecords = await _dbContext.IdempotencyRecords
            .Where(r => r.ExpiresAtUtc <= utcNow)
            .ToListAsync(context.CancellationToken);

        if (expiredIdempotencyRecords.Count > 0)
        {
            _dbContext.IdempotencyRecords.RemoveRange(expiredIdempotencyRecords);
            await _dbContext.SaveChangesAsync(context.CancellationToken);
        }

        _logger.LogInformation(
            "CleanupExpiredTokensJob completed: removed {TokenCount} refresh tokens and {IdempotencyCount} idempotency records.",
            deletedTokens, expiredIdempotencyRecords.Count);
    }
}

[DisallowConcurrentExecution]
public sealed class SystemHeartbeatJob : IJob
{
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<SystemHeartbeatJob> _logger;

    public SystemHeartbeatJob(IDateTimeProvider dateTimeProvider, ILogger<SystemHeartbeatJob> logger)
    {
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    public Task Execute(IJobExecutionContext context)
    {
        _logger.LogInformation("SystemHeartbeatJob tick at {UtcNow:O}", _dateTimeProvider.UtcNow);
        return Task.CompletedTask;
    }
}
