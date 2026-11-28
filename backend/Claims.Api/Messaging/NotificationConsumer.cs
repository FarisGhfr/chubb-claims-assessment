using System.Text.Json;
using Claims.Infrastructure;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace Claims.Api.Messaging;

public sealed class NotificationConsumer(ClaimEventStore store, IOptions<KafkaOptions> options, ILogger<NotificationConsumer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig { BootstrapServers = settings.BootstrapServers, GroupId = settings.ConsumerGroup, AutoOffsetReset = AutoOffsetReset.Earliest, EnableAutoCommit = false, SessionTimeoutMs = settings.ConsumerSessionTimeoutMs, HeartbeatIntervalMs = settings.ConsumerHeartbeatIntervalMs }).Build();
        consumer.Subscribe(settings.Topic);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? message;
                try { message = consumer.Consume(stoppingToken); }
                catch (ConsumeException e) { logger.LogWarning("Kafka consume failed ({Code}); retrying.", e.Error.Code); await Task.Delay(1000, stoppingToken); continue; }
                ClaimSubmittedEvent? item;
                try { item = string.IsNullOrWhiteSpace(message.Message?.Value) || message.Message.Value.Length > 4096 ? null : JsonSerializer.Deserialize<ClaimSubmittedEvent>(message.Message.Value); }
                catch (JsonException) { item = null; }
                if (item is null || item.Version != 1 || item.EventId == Guid.Empty)
                {
                    logger.LogWarning("Ignoring invalid claim event.");
                    try { consumer.Commit(message); }
                    catch (KafkaException e) { logger.LogWarning("Kafka commit failed ({Code}); the event may be redelivered.", e.Error.Code); }
                    continue;
                }
                // Do not commit until durable processing succeeds. Redelivery is deduplicated by EventId.
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        if (!await store.RecordNotification(item.EventId, stoppingToken)) logger.LogWarning("Ignoring claim event absent from the outbox.");
                        consumer.Commit(message);
                        break;
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                    catch (KafkaException e) { logger.LogWarning("Kafka commit failed ({Code}); the event may be redelivered.", e.Error.Code); break; }
                    catch (Exception e) { logger.LogWarning("Notification processing failed ({ErrorType}); retrying.", e.GetType().Name); await Task.Delay(2000, stoppingToken); }
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally { consumer.Close(); }
    }
}
