using System.Text.Json;
using OutboxProcessor.Processing;
using OutboxProcessor.Tenants;

namespace OutboxProcessor.Publishing;

public sealed class HttpEventPublisher(IHttpClientFactory httpClientFactory) : IEventPublisher
{
    public const string ClientName = "EventEndpoint";

    public async Task<IReadOnlyList<EventResult>> PublishAsync(
        Tenant tenant,
        IReadOnlyList<OutboxMessage> messages,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var batch = new EventBatch(tenant.Id, messages.Select(m => JsonSerializer.Deserialize<JsonElement>(m.Payload)));

        // Not cancellable once sent: abandoning the response would resend accepted events.
        // The client's timeout still applies.
        using var client = httpClientFactory.CreateClient(ClientName);
        using var response = await client.PostAsJsonAsync((Uri?)null, batch, CancellationToken.None);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<List<EventResult>>(CancellationToken.None)
            ?? throw new InvalidOperationException("The event endpoint returned no results.");
    }

    private sealed record EventBatch(Guid TenantId, IEnumerable<JsonElement> Events);
}
