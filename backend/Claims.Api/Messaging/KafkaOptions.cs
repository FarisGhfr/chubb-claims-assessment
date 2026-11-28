namespace Claims.Api.Messaging;

public sealed class KafkaOptions
{
    public bool Enabled { get; set; }
    public string BootstrapServers { get; set; } = "127.0.0.1:9092";
    public string Topic { get; set; } = "claims.submitted.v1";
    public string ConsumerGroup { get; set; } = "claims-notifications-v1";
    public int ConsumerSessionTimeoutMs { get; set; } = 45000;
    public int ConsumerHeartbeatIntervalMs { get; set; } = 3000;
}
public sealed record ClaimSubmittedEvent(Guid EventId, int Version);
