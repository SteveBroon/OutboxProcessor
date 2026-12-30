using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using OutboxProcessor.Options;
using OutboxProcessor.Publishing;
using OutboxProcessor.Security;
using OutboxProcessor.Tenants;

namespace OutboxProcessor.Processing;

public sealed class TenantOutbox(
    IOptions<SchedulerOptions> options,
    IConnectionStringDecryptor decryptor) : ITenantOutbox
{
    public async Task<IReadOnlyList<OutboxMessage>> ClaimAsync(
        Tenant tenant,
        Guid claimId,
        int batchSize,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(decryptor.Decrypt(tenant.EncryptedConnectionString));
        await connection.OpenAsync(cancellationToken);

        await using var command = CreateProcedure("dbo.outbox_claim", connection, claimId);
        command.Parameters.Add("@batch_size", SqlDbType.Int).Value = batchSize;
        command.Parameters.Add("@lease_seconds", SqlDbType.Int).Value =
            (int)options.Value.ClaimDuration.TotalSeconds;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var messages = new List<OutboxMessage>();
        while (await reader.ReadAsync(cancellationToken))
        {
            messages.Add(new OutboxMessage(
                reader.GetGuid(reader.GetOrdinal("event_id")),
                reader.GetString(reader.GetOrdinal("payload"))));
        }

        return messages;
    }

    public async Task ApplyResultsAsync(
        Tenant tenant,
        Guid claimId,
        IReadOnlyList<EventResult> results,
        CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(results.Select(r => new
        {
            id = r.EventId,
            success = r.Success,
            permanent = r.Permanent,
            error = r.Message
        }));

        await using var connection = new SqlConnection(decryptor.Decrypt(tenant.EncryptedConnectionString));
        await connection.OpenAsync(cancellationToken);

        await using var command = CreateProcedure("dbo.outbox_apply_results", connection, claimId);
        command.Parameters.Add("@results", SqlDbType.NVarChar, -1).Value = json;

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static SqlCommand CreateProcedure(string name, SqlConnection connection, Guid claimId)
    {
        var command = new SqlCommand(name, connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@claim_id", SqlDbType.UniqueIdentifier).Value = claimId;
        return command;
    }
}
