using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using SaludConecta.Consultation.Application.Abstractions;
using SaludConecta.Consultation.Domain.Model.Entities;
using SaludConecta.Consultation.Domain.Repositories;

namespace SaludConecta.Consultation.Infrastructure.Messaging;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string Username { get; set; } = "saludconecta";
    public string Password { get; set; } = "saludconecta_local";
    /// <summary>Broker virtual host. Hosted brokers such as CloudAMQP use one per account.</summary>
    public string VirtualHost { get; set; } = "/";
    /// <summary>Connect with TLS (AMQPS, usually port 5671), as hosted brokers require.</summary>
    public bool UseTls { get; set; }
    public string ExchangeName { get; set; } = "saludconecta.events";
    public bool Enabled { get; set; } = true;

    public ConnectionFactory CreateConnectionFactory(string clientProvidedName) => new()
    {
        HostName = Host,
        Port = Port,
        UserName = Username,
        Password = Password,
        VirtualHost = VirtualHost,
        Ssl = new SslOption { Enabled = UseTls, ServerName = Host },
        ClientProvidedName = clientProvidedName
    };
}

public sealed record EventEnvelope(
    Guid EventId,
    string EventType,
    int Version,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    string Producer,
    JsonElement Payload);

public sealed class OutboxPublisherBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<OutboxPublisherBackgroundService> _logger;

    public OutboxPublisherBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        ILogger<OutboxPublisherBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("RabbitMQ Outbox publisher is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PublishBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Outbox publisher cycle failed; will retry.");
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private async Task PublishBatchAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var outboxRepository = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var pending = await outboxRepository.GetUnpublishedAsync(20, cancellationToken);
        if (pending.Count == 0)
        {
            return;
        }

        var factory = _options.CreateConnectionFactory("consultation-service.outbox");

        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);

        await channel.ExchangeDeclareAsync(
            exchange: _options.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: cancellationToken);

        foreach (var message in pending)
        {
            try
            {
                using var payloadDoc = JsonDocument.Parse(message.PayloadJson);
                var envelope = new
                {
                    eventId = message.EventId,
                    eventType = message.EventType,
                    version = message.Version,
                    occurredAt = message.OccurredAt,
                    correlationId = message.CorrelationId,
                    producer = message.Producer,
                    payload = payloadDoc.RootElement
                };

                var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope));
                var properties = new BasicProperties
                {
                    Persistent = true,
                    ContentType = "application/json",
                    MessageId = message.EventId.ToString(),
                    CorrelationId = message.CorrelationId
                };

                await channel.BasicPublishAsync(
                    exchange: _options.ExchangeName,
                    routingKey: message.RoutingKey,
                    mandatory: false,
                    basicProperties: properties,
                    body: body,
                    cancellationToken: cancellationToken);

                message.PublishedAt = DateTimeOffset.UtcNow;
                message.LastError = null;
            }
            catch (Exception ex)
            {
                message.RetryCount += 1;
                message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                _logger.LogError(ex, "Failed to publish outbox message {EventId} ({EventType})", message.EventId, message.EventType);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

public sealed class IntegrationEventsConsumerBackgroundService : BackgroundService
{
    private static readonly string[] ConsumedRoutingKeys =
    [
        "resources-integrated",
        "source-unavailable",
        "integrity-discrepancy-detected",
        "documents-linked"
    ];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RabbitMqOptions _options;
    private readonly ILogger<IntegrationEventsConsumerBackgroundService> _logger;

    public IntegrationEventsConsumerBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<RabbitMqOptions> options,
        ILogger<IntegrationEventsConsumerBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("RabbitMQ consumer is disabled.");
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunConsumerAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "RabbitMQ consumer disconnected; reconnecting in 5 seconds.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task RunConsumerAsync(CancellationToken stoppingToken)
    {
        var factory = _options.CreateConnectionFactory("consultation-service.consumer");

        await using var connection = await factory.CreateConnectionAsync(stoppingToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await channel.ExchangeDeclareAsync(
            exchange: _options.ExchangeName,
            type: ExchangeType.Topic,
            durable: true,
            autoDelete: false,
            cancellationToken: stoppingToken);

        foreach (var routingKey in ConsumedRoutingKeys)
        {
            var queueName = $"consultation-service.{routingKey}";
            var dlqName = $"{queueName}.dlq";

            await channel.QueueDeclareAsync(dlqName, durable: true, exclusive: false, autoDelete: false, cancellationToken: stoppingToken);

            var queueArgs = new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = dlqName
            };

            await channel.QueueDeclareAsync(queueName, durable: true, exclusive: false, autoDelete: false, arguments: queueArgs, cancellationToken: stoppingToken);
            await channel.QueueBindAsync(queueName, _options.ExchangeName, routingKey, cancellationToken: stoppingToken);

            var consumer = new AsyncEventingBasicConsumer(channel);
            consumer.ReceivedAsync += async (_, args) =>
            {
                await HandleMessageAsync(channel, args, stoppingToken);
            };

            await channel.BasicConsumeAsync(queue: queueName, autoAck: false, consumer: consumer, cancellationToken: stoppingToken);
        }

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task HandleMessageAsync(IChannel channel, BasicDeliverEventArgs args, CancellationToken cancellationToken)
    {
        try
        {
            var rawJson = Encoding.UTF8.GetString(args.Body.Span);
            var envelope = JsonSerializer.Deserialize<EventEnvelope>(rawJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (envelope is null)
            {
                await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken: cancellationToken);
                return;
            }

            var processed = false;
            Exception? lastException = null;

            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var correlationContext = scope.ServiceProvider.GetRequiredService<ICorrelationContext>();
                    correlationContext.CorrelationId = envelope.CorrelationId;

                    var inboxRepository = scope.ServiceProvider.GetRequiredService<IInboxRepository>();
                    if (await inboxRepository.ExistsAsync(envelope.EventId, cancellationToken))
                    {
                        _logger.LogInformation("Ignoring duplicate event {EventId} ({EventType})", envelope.EventId, envelope.EventType);
                        processed = true;
                        break;
                    }

                    var processor = scope.ServiceProvider.GetService<IIntegrationEventProcessor>();
                    if (processor is not null)
                    {
                        await processor.ProcessAsync(
                            envelope.EventType,
                            envelope.Payload.GetRawText(),
                            envelope.CorrelationId,
                            cancellationToken);
                    }

                    await inboxRepository.AddAsync(new InboxMessage
                    {
                        EventId = envelope.EventId,
                        EventType = envelope.EventType,
                        ReceivedAt = DateTimeOffset.UtcNow,
                        ProcessedAt = DateTimeOffset.UtcNow
                    }, cancellationToken);

                    var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                    await unitOfWork.SaveChangesAsync(cancellationToken);

                    processed = true;
                    break;
                }
                catch (Exception ex) when (attempt < 3)
                {
                    lastException = ex;
                    _logger.LogWarning(ex, "Attempt {Attempt} failed for event {EventId} ({EventType})", attempt, envelope.EventId, envelope.EventType);
                    await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
                }
                catch (Exception ex)
                {
                    lastException = ex;
                }
            }

            if (processed)
            {
                await channel.BasicAckAsync(args.DeliveryTag, multiple: false, cancellationToken: cancellationToken);
            }
            else
            {
                _logger.LogError(lastException, "Event {EventId} ({EventType}) failed after 3 attempts; sending to DLQ.", envelope.EventId, envelope.EventType);
                await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error processing RabbitMQ delivery {DeliveryTag}", args.DeliveryTag);
            await channel.BasicNackAsync(args.DeliveryTag, multiple: false, requeue: false, cancellationToken: cancellationToken);
        }
    }
}
