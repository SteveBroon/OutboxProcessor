namespace OutboxProcessor.Options;

public sealed class EventEndpointOptions
{
    public const string SectionName = "EventEndpoint";

    public string Url { get; set; } = "";

    // Must be shorter than the lease and the claim, so a request cannot outlive either.
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    // Retries apply only when the endpoint cannot be reached.
    public int MaxRetries { get; set; } = 3;
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
