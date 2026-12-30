using OutboxProcessor.Tenants;

namespace OutboxProcessor.Processing;

public interface ITenantProcessor
{
    /// <summary>Publishes one batch from the tenant's outbox and returns the number of events claimed.</summary>
    Task<int> ProcessAsync(TenantLease lease, CancellationToken cancellationToken);
}
