namespace OutboxProcessor.Tenants;

public sealed record Tenant(Guid Id, string Name, string EncryptedConnectionString)
{
    // Keeps the connection string out of logs.
    public override string ToString() => $"Tenant {Id} ({Name})";
}
