namespace OutboxProcessor.Processing;

public sealed record OutboxMessage(Guid EventId, string Payload);
