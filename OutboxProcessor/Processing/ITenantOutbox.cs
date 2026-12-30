using OutboxProcessor.Publishing;
using OutboxProcessor.Tenants;

namespace OutboxProcessor.Processing;

public interface ITenantOutbox
{
    /// <summary>
    /// Claims up to <paramref name="batchSize"/> pending events so no other worker sends them.
    /// </summary>
    Task<IReadOnlyList<OutboxMessage>> ClaimAsync(
        Tenant tenant,
        Guid claimId,
        int batchSize,
        CancellationToken cancellationToken);

    /// <summary>Records the endpoint's results for the events held by the claim.</summary>
    Task ApplyResultsAsync(
        Tenant tenant,
        Guid claimId,
        IReadOnlyList<EventResult> results,
        CancellationToken cancellationToken);
}
