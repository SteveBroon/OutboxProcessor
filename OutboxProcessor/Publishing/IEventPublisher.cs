using OutboxProcessor.Processing;
using OutboxProcessor.Tenants;

namespace OutboxProcessor.Publishing;

public interface IEventPublisher
{
    /// <summary>Sends the events in one request and returns the endpoint's result for each.</summary>
    Task<IReadOnlyList<EventResult>> PublishAsync(
        Tenant tenant,
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken cancellationToken);
}
