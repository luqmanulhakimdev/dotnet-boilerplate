using System.Diagnostics;
using System.Net.Http.Json;
using DotNetBoilerplate.Application.DTOs.External;
using DotNetBoilerplate.Domain.Interfaces;
using Microsoft.Extensions.Logging;

namespace DotNetBoilerplate.Infrastructure.ExternalApis;

public sealed class ExternalApiSettings
{
    public const string SectionName = "ExternalApi";
    public string BaseUrl { get; set; } = "https://jsonplaceholder.typicode.com/";
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class ExternalApiClient : IExternalApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ICurrentUserService _currentUserService;
    private readonly IAppMetrics _metrics;
    private readonly ILogger<ExternalApiClient> _logger;

    public ExternalApiClient(
        HttpClient httpClient,
        ICurrentUserService currentUserService,
        IAppMetrics metrics,
        ILogger<ExternalApiClient> logger)
    {
        _httpClient = httpClient;
        _currentUserService = currentUserService;
        _metrics = metrics;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ExternalPostDto>> GetPostsAsync(int limit = 10, CancellationToken cancellationToken = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, 100);
        return await ExecuteWithMetricsAsync(
            "jsonplaceholder.get_posts",
            async ct =>
            {
                using var request = CreateRequest(HttpMethod.Get, $"posts?_limit={clampedLimit}");
                using var response = await _httpClient.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                var posts = await response.Content.ReadFromJsonAsync<List<ExternalPostDto>>(cancellationToken: ct);
                return (IReadOnlyList<ExternalPostDto>)(posts ?? []);
            },
            cancellationToken);
    }

    public async Task<ExternalPostDto?> GetPostByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await ExecuteWithMetricsAsync(
            "jsonplaceholder.get_post_by_id",
            async ct =>
            {
                using var request = CreateRequest(HttpMethod.Get, $"posts/{id}");
                using var response = await _httpClient.SendAsync(request, ct);
                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                    return null;

                response.EnsureSuccessStatusCode();
                return await response.Content.ReadFromJsonAsync<ExternalPostDto>(cancellationToken: ct);
            },
            cancellationToken);
    }

    private HttpRequestMessage CreateRequest(HttpMethod method, string relativeUrl)
    {
        var request = new HttpRequestMessage(method, relativeUrl);
        if (!string.IsNullOrWhiteSpace(_currentUserService.CorrelationId))
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", _currentUserService.CorrelationId);

        return request;
    }

    private async Task<T> ExecuteWithMetricsAsync<T>(
        string operationName,
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await action(cancellationToken);
            sw.Stop();
            _metrics.RecordExternalApiCall(operationName, true, sw.Elapsed.TotalMilliseconds);
            return result;
        }
        catch (Exception ex)
        {
            sw.Stop();
            _metrics.RecordExternalApiCall(operationName, false, sw.Elapsed.TotalMilliseconds);
            _logger.LogError(ex, "External API call {Operation} failed after {DurationMs}ms", operationName, sw.Elapsed.TotalMilliseconds);
            throw;
        }
    }
}
