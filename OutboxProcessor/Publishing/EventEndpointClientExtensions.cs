using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using OutboxProcessor.Options;
using Polly;

namespace OutboxProcessor.Publishing;

public static class EventEndpointClientExtensions
{
    public static IServiceCollection AddEventEndpointClient(this IServiceCollection services)
    {
        services
            .AddHttpClient(HttpEventPublisher.ClientName, (provider, client) =>
            {
                var endpoint = provider.GetRequiredService<IOptions<EventEndpointOptions>>().Value;
                client.BaseAddress = new Uri(endpoint.Url);
                client.Timeout = endpoint.Timeout;
            })
            .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
            {
                ConnectTimeout = provider.GetRequiredService<IOptions<EventEndpointOptions>>().Value.ConnectTimeout
            })
            .AddResilienceHandler("unreachable-retry", (pipeline, context) =>
            {
                var endpoint = context.ServiceProvider.GetRequiredService<IOptions<EventEndpointOptions>>().Value;

                // All attempts share the client's timeout.
                pipeline.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = endpoint.MaxRetries,
                    Delay = endpoint.RetryDelay,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    ShouldHandle = args => ValueTask.FromResult(
                        IsUnreachable(args.Outcome.Exception, args.Context.CancellationToken))
                });
            });

        return services;
    }

    /// <summary>
    /// True only if no connection was made, so the endpoint cannot have received the events and resending
    /// is safe.
    /// </summary>
    private static bool IsUnreachable(Exception? exception, CancellationToken cancellationToken) =>
        exception switch
        {
            HttpRequestException ex => ex.HttpRequestError
                is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError,

            // A connect timeout. The client's own timeout cancels the token, so it is excluded.
            OperationCanceledException { InnerException: TimeoutException } =>
                !cancellationToken.IsCancellationRequested,

            _ => false
        };
}
