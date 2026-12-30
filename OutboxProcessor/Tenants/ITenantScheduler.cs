namespace OutboxProcessor.Tenants;

public interface ITenantScheduler
{
    /// <summary>Claims the most overdue tenant slot, or returns null if none is due.</summary>
    Task<TenantLease?> ClaimAsync(string worker, CancellationToken cancellationToken);

    /// <summary>
    /// Releases the claim, reporting how many events were claimed and whether the tenant could not be
    /// processed. The database decides when the slot is next due.
    /// </summary>
    Task ReleaseAsync(TenantLease lease, int rows, bool failed, CancellationToken cancellationToken);
}
