using Microsoft.Extensions.Options;
using OutboxProcessor.Options;
using OutboxProcessor.Publishing;
using OutboxProcessor.Tenants;

namespace OutboxProcessor.Processing;

public sealed class TenantProcessor(
    ITenantOutbox outbox,
    IEventPublisher publisher,
    IOptions<SchedulerOptions> options,
    ILogger<TenantProcessor> logger) : ITenantProcessor
{
    public async Task<int> ProcessAsync(TenantLease lease, CancellationToken cancellationToken)
    {
        var tenant = lease.Tenant;
        var claimId = Guid.NewGuid();
        var messages = await outbox.ClaimAsync(tenant, claimId, options.Value.BatchSize, cancellationToken);

        if (messages.Count > 0)
        {
            // If the call fails this throws, and the events stay claimed until the claim expires.
            var results = await publisher.PublishAsync(tenant, messages, cancellationToken);

            // Not cancelled on shutdown: the endpoint has already handled these events.
            await outbox.ApplyResultsAsync(tenant, claimId, results, CancellationToken.None);
            LogResults(tenant, results);
        }

        return messages.Count;
    }

    private void LogResults(Tenant tenant, IReadOnlyList<EventResult> results)
    {
        foreach (var result in results.Where(r => !r.Success))
        {
            logger.Log(result.Permanent ? LogLevel.Error : LogLevel.Warning,
                "Event {EventId} for tenant {TenantId} failed (permanent: {Permanent}): {Reason}",
                result.EventId, tenant.Id, result.Permanent, result.Message);
        }

        logger.LogInformation("Tenant {TenantId}: {Succeeded} of {Total} events succeeded",
            tenant.Id, results.Count(r => r.Success), results.Count);
    }
}
