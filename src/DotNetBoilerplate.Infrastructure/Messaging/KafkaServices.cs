using System.Text;
using System.Text.Json;
using Confluent.Kafka;
using DotNetBoilerplate.Application.Events;
using DotNetBoilerplate.Domain.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DotNetBoilerplate.Infrastructure.Messaging;

public sealed class KafkaSettings
{
    public const string SectionName = "Kafka";
    public bool Enabled { get; set; } = false;
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string GroupId { get; set; } = "dotnet-boilerplate-group";
    public string ClientId { get; set; } = "dotnet-boilerplate-api";
}

public sealed class KafkaProducerService : IMessageProducer, IDisposable
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IProducer<string, string>? _producer;
    private readonly KafkaSettings _settings;
    private readonly ILogger<KafkaProducerService> _logger;

    public KafkaProducerService(IOptions<KafkaSettings> options, ILogger<KafkaProducerService> logger)
    {
        _settings = options.Value;
        _logger = logger;

        if (_settings.Enabled)
        {
            var config = new ProducerConfig
            {
                BootstrapServers = _settings.BootstrapServers,
                ClientId = _settings.ClientId,
                Acks = Acks.All,
                EnableIdempotence = true,
                MessageTimeoutMs = 5000
            };

            _producer = new ProducerBuilder<string, string>(config).Build();
        }
    }

    public async Task PublishAsync<T>(
        string topic,
        string key,
        T message,
        IDictionary<string, string>? headers = null,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled || _producer is null)
        {
            _logger.LogDebug("Kafka is disabled. Skipping publish to topic {Topic} with key {Key}.", topic, key);
            return;
        }

        var kafkaHeaders = new Headers();
        if (headers is not null)
        {
            foreach (var (headerKey, headerValue) in headers)
            {
                kafkaHeaders.Add(headerKey, Encoding.UTF8.GetBytes(headerValue));
            }
        }

        var kafkaMessage = new Message<string, string>
        {
            Key = key,
            Value = JsonSerializer.Serialize(message, SerializerOptions),
            Headers = kafkaHeaders
        };

        var result = await _producer.ProduceAsync(topic, kafkaMessage, cancellationToken);
        _logger.LogInformation(
            "Published Kafka message to {Topic} [Partition {Partition}, Offset {Offset}] Key={Key}",
            result.Topic, result.Partition.Value, result.Offset.Value, key);
    }

    public void Dispose()
    {
        _producer?.Flush(TimeSpan.FromSeconds(5));
        _producer?.Dispose();
    }
}

public sealed class ProductEventsConsumerWorker : BackgroundService
{
    private readonly KafkaSettings _settings;
    private readonly ILogger<ProductEventsConsumerWorker> _logger;

    public ProductEventsConsumerWorker(IOptions<KafkaSettings> options, ILogger<ProductEventsConsumerWorker> logger)
    {
        _settings = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            _logger.LogInformation("Kafka consumer worker is disabled via configuration.");
            return;
        }

        await Task.Yield();

        var config = new ConsumerConfig
        {
            BootstrapServers = _settings.BootstrapServers,
            GroupId = _settings.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };

        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(KafkaTopics.ProductEvents);
        _logger.LogInformation("Kafka consumer subscribed to topic {Topic}.", KafkaTopics.ProductEvents);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = consumer.Consume(TimeSpan.FromSeconds(1));
                    if (result?.Message is null)
                        continue;

                    var correlationHeader = result.Message.Headers?
                        .FirstOrDefault(h => h.Key == "X-Correlation-Id");
                    var correlationId = correlationHeader is not null
                        ? Encoding.UTF8.GetString(correlationHeader.GetValueBytes())
                        : "none";

                    _logger.LogInformation(
                        "Consumed Kafka event on {Topic} Key={Key} CorrelationId={CorrelationId} Payload={Payload}",
                        result.Topic, result.Message.Key, correlationId, result.Message.Value);

                    consumer.Commit(result);
                }
                catch (ConsumeException ex)
                {
                    _logger.LogError(ex, "Kafka consume error: {Reason}", ex.Error.Reason);
                    await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Kafka consumer worker shutting down.");
        }
        finally
        {
            consumer.Close();
        }
    }
}
