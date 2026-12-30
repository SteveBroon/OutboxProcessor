namespace OutboxProcessor.Tenants;

public sealed record TenantLease(Tenant Tenant, int WorkerSlot, string Worker);
