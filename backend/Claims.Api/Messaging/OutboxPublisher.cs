using System.Text.Json;
using Claims.Infrastructure;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace Claims.Api.Messaging;

public sealed class OutboxPublisher(ClaimEventStore store, IOptions<KafkaOptions> options, ILogger<OutboxPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var producer = new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = settings.BootstrapServers, EnableIdempotence = true, Acks = Acks.All, MessageTimeoutMs = 5000 }).Build();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                foreach (var item in await store.Pending(stoppingToken))
                {
                    var payload = JsonSerializer.Serialize(new ClaimSubmittedEvent(item.Id, 1));
                    await producer.ProduceAsync(settings.Topic, new Message<string, string> { Key = item.TenantId.ToString(), Value = payload }, stoppingToken);
                    await store.MarkPublished(item.Id, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Kafka outbox delivery failed ({ErrorType}); pending events will be retried.", e.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); } catch (OperationCanceledException) { break; }
        }
    }
}
