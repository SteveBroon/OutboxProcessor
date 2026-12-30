namespace OutboxProcessor.Publishing;

public sealed record EventResult(Guid EventId, bool Success, bool Permanent, string? Message);
