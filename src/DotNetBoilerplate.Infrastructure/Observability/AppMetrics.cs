using System.Diagnostics.Metrics;
using DotNetBoilerplate.Domain.Interfaces;

namespace DotNetBoilerplate.Infrastructure.Observability;

public sealed class AppMetrics : IAppMetrics
{
    public const string MeterName = "DotNetBoilerplate.Metrics";

    private readonly Counter<long> _productsCreated;
    private readonly Counter<long> _productsUpdated;
    private readonly Counter<long> _productsDeleted;
    private readonly Counter<long> _cacheHits;
    private readonly Counter<long> _cacheMisses;
    private readonly Counter<long> _kafkaMessagesPublished;
    private readonly Histogram<double> _externalApiDurationMs;

    public AppMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);

        _productsCreated = meter.CreateCounter<long>("boilerplate_products_created_total", description: "Total products created");
        _productsUpdated = meter.CreateCounter<long>("boilerplate_products_updated_total", description: "Total products updated");
        _productsDeleted = meter.CreateCounter<long>("boilerplate_products_deleted_total", description: "Total products soft-deleted");
        _cacheHits = meter.CreateCounter<long>("boilerplate_cache_hits_total", description: "Total cache hits");
        _cacheMisses = meter.CreateCounter<long>("boilerplate_cache_misses_total", description: "Total cache misses");
        _kafkaMessagesPublished = meter.CreateCounter<long>("boilerplate_kafka_published_total", description: "Total Kafka messages published");
        _externalApiDurationMs = meter.CreateHistogram<double>("boilerplate_external_api_duration_ms", unit: "ms", description: "External API call duration in ms");
    }

    public void RecordProductCreated() => _productsCreated.Add(1);
    public void RecordProductUpdated() => _productsUpdated.Add(1);
    public void RecordProductDeleted() => _productsDeleted.Add(1);

    public void RecordCacheHit(string cacheKeyPrefix) =>
        _cacheHits.Add(1, new KeyValuePair<string, object?>("prefix", cacheKeyPrefix));

    public void RecordCacheMiss(string cacheKeyPrefix) =>
        _cacheMisses.Add(1, new KeyValuePair<string, object?>("prefix", cacheKeyPrefix));

    public void RecordKafkaMessagePublished(string topic) =>
        _kafkaMessagesPublished.Add(1, new KeyValuePair<string, object?>("topic", topic));

    public void RecordExternalApiCall(string target, bool success, double durationMs) =>
        _externalApiDurationMs.Record(
            durationMs,
            new KeyValuePair<string, object?>("target", target),
            new KeyValuePair<string, object?>("success", success));
}
