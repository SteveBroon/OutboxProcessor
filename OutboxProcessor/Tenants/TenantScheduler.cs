using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using OutboxProcessor.Options;

namespace OutboxProcessor.Tenants;

public sealed class TenantScheduler(
    IConfiguration configuration,
    IOptions<SchedulerOptions> options) : ITenantScheduler
{
    private readonly string _connectionString =
        configuration.GetConnectionString("Master") is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException("Connection string 'Master' is not configured.");

    public async Task<TenantLease?> ClaimAsync(string worker, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = CreateProcedure("dbo.schedule_claim", connection);
        command.Parameters.Add("@worker", SqlDbType.VarChar, 128).Value = worker;
        command.Parameters.Add("@lease_seconds", SqlDbType.Int).Value =
            (int)options.Value.LeaseDuration.TotalSeconds;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var tenant = new Tenant(
            reader.GetGuid(reader.GetOrdinal("tenant_id")),
            reader.GetString(reader.GetOrdinal("name")),
            reader.GetString(reader.GetOrdinal("connection_string")));

        return new TenantLease(tenant, reader.GetInt32(reader.GetOrdinal("worker_slot")), worker);
    }

    public async Task ReleaseAsync(TenantLease lease, int rows, bool failed, CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = CreateProcedure("dbo.schedule_release", connection);
        command.Parameters.Add("@tenant_id", SqlDbType.UniqueIdentifier).Value = lease.Tenant.Id;
        command.Parameters.Add("@worker_slot", SqlDbType.Int).Value = lease.WorkerSlot;
        command.Parameters.Add("@worker", SqlDbType.VarChar, 128).Value = lease.Worker;
        command.Parameters.Add("@rows", SqlDbType.Int).Value = rows;
        command.Parameters.Add("@batch_size", SqlDbType.Int).Value = options.Value.BatchSize;
        command.Parameters.Add("@failed", SqlDbType.Bit).Value = failed;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static SqlCommand CreateProcedure(string name, SqlConnection connection) =>
        new(name, connection) { CommandType = CommandType.StoredProcedure };
}
