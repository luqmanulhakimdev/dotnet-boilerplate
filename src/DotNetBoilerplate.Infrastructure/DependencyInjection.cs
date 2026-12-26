using DotNetBoilerplate.Application.DTOs.External;
using DotNetBoilerplate.Domain.Interfaces;
using DotNetBoilerplate.Infrastructure.Caching;
using DotNetBoilerplate.Infrastructure.ExternalApis;
using DotNetBoilerplate.Infrastructure.Jobs;
using DotNetBoilerplate.Infrastructure.Messaging;
using DotNetBoilerplate.Infrastructure.Observability;
using DotNetBoilerplate.Infrastructure.Persistence;
using DotNetBoilerplate.Infrastructure.Persistence.Repositories;
using DotNetBoilerplate.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Quartz;

namespace DotNetBoilerplate.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // Options
        services.Configure<JwtSettings>(configuration.GetSection(JwtSettings.SectionName));
        services.Configure<RedisSettings>(configuration.GetSection(RedisSettings.SectionName));
        services.Configure<KafkaSettings>(configuration.GetSection(KafkaSettings.SectionName));
        services.Configure<QuartzSettings>(configuration.GetSection(QuartzSettings.SectionName));
        services.Configure<ExternalApiSettings>(configuration.GetSection(ExternalApiSettings.SectionName));

        // PostgreSQL + EF Core
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)));

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IProductRepository, ProductRepository>();
        services.AddScoped<IUserRepository, UserRepository>();

        // Security & Core Services
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<IAppMetrics, AppMetrics>();

        // Redis Caching (falls back to DistributedMemoryCache when Redis.Enabled = false)
        var redisSettings = configuration.GetSection(RedisSettings.SectionName).Get<RedisSettings>() ?? new RedisSettings();
        if (redisSettings.Enabled)
        {
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = redisSettings.ConnectionString;
                options.InstanceName = redisSettings.InstanceName;
            });
        }
        else
        {
            services.AddDistributedMemoryCache();
        }
        services.AddScoped<ICacheService, RedisCacheService>();

        // Kafka Producer & Consumer Worker
        services.AddSingleton<IMessageProducer, KafkaProducerService>();
        services.AddHostedService<ProductEventsConsumerWorker>();

        // Quartz.NET Scheduler & Background Jobs
        var quartzSettings = configuration.GetSection(QuartzSettings.SectionName).Get<QuartzSettings>() ?? new QuartzSettings();
        if (quartzSettings.Enabled)
        {
            services.AddQuartz(q =>
            {
                var cleanupJobKey = new JobKey(nameof(CleanupExpiredTokensJob));
                q.AddJob<CleanupExpiredTokensJob>(opts => opts.WithIdentity(cleanupJobKey));
                q.AddTrigger(opts => opts
                    .ForJob(cleanupJobKey)
                    .WithIdentity($"{nameof(CleanupExpiredTokensJob)}-trigger")
                    .WithCronSchedule(quartzSettings.CleanupExpiredTokensCron));

                var heartbeatJobKey = new JobKey(nameof(SystemHeartbeatJob));
                q.AddJob<SystemHeartbeatJob>(opts => opts.WithIdentity(heartbeatJobKey));
                q.AddTrigger(opts => opts
                    .ForJob(heartbeatJobKey)
                    .WithIdentity($"{nameof(SystemHeartbeatJob)}-trigger")
                    .WithCronSchedule(quartzSettings.HeartbeatCron));
            });

            services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
        }

        // Typed External API HttpClient with Standard Resilience (Retry, Circuit Breaker, Timeout)
        var externalApiSettings = configuration.GetSection(ExternalApiSettings.SectionName).Get<ExternalApiSettings>()
            ?? new ExternalApiSettings();

        services.AddHttpClient<IExternalApiClient, ExternalApiClient>(client =>
        {
            client.BaseAddress = new Uri(externalApiSettings.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(externalApiSettings.TimeoutSeconds);
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        })
        .AddStandardResilienceHandler();

        return services;
    }
}
