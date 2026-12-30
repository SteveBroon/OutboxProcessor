using Microsoft.Extensions.Options;
using OutboxProcessor;
using OutboxProcessor.Options;
using OutboxProcessor.Processing;
using OutboxProcessor.Publishing;
using OutboxProcessor.Security;
using OutboxProcessor.Tenants;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddOptions<SchedulerOptions>()
    .BindConfiguration(SchedulerOptions.SectionName)
    .Validate(o => o.WorkerCount > 0, "Scheduler:WorkerCount must be positive.")
    .Validate(o => o.BatchSize > 0, "Scheduler:BatchSize must be positive.")
    .Validate(o => o.LeaseDuration >= TimeSpan.FromSeconds(1), "Scheduler:LeaseDuration must be at least 1 second.")
    .Validate(o => o.ClaimDuration >= TimeSpan.FromSeconds(1), "Scheduler:ClaimDuration must be at least 1 second.")
    .Validate(o => o.IdleDelay > TimeSpan.Zero, "Scheduler:IdleDelay must be positive.")
    .ValidateOnStart();

builder.Services.AddOptions<EncryptionOptions>()
    .BindConfiguration(EncryptionOptions.SectionName)
    .Validate(
        o => o.Key is not null
            && Convert.TryFromBase64String(o.Key, new byte[33], out var length)
            && length == 32,
        "Encryption:Key must be a Base64-encoded 32-byte key.")
    .ValidateOnStart();

builder.Services.AddOptions<EventEndpointOptions>()
    .BindConfiguration(EventEndpointOptions.SectionName)
    .Validate(
        o => Uri.TryCreate(o.Url, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps),
        "EventEndpoint:Url must be an absolute http or https URL.")
    .Validate<IOptions<SchedulerOptions>>(
        (endpoint, scheduler) => endpoint.Timeout > TimeSpan.Zero
            && endpoint.Timeout < scheduler.Value.LeaseDuration
            && endpoint.Timeout < scheduler.Value.ClaimDuration,
        "EventEndpoint:Timeout must be positive and shorter than Scheduler:LeaseDuration and ClaimDuration.")
    .Validate(o => o.MaxRetries > 0, "EventEndpoint:MaxRetries must be positive.")
    .Validate(o => o.RetryDelay >= TimeSpan.Zero, "EventEndpoint:RetryDelay cannot be negative.")
    .Validate(o => o.ConnectTimeout > TimeSpan.Zero, "EventEndpoint:ConnectTimeout must be positive.")
    .ValidateOnStart();

builder.Services.AddEventEndpointClient();

builder.Services.AddSingleton<IConnectionStringDecryptor, AesConnectionStringDecryptor>();
builder.Services.AddSingleton<ITenantScheduler, TenantScheduler>();
builder.Services.AddSingleton<ITenantOutbox, TenantOutbox>();
builder.Services.AddSingleton<IEventPublisher, HttpEventPublisher>();
builder.Services.AddSingleton<ITenantProcessor, TenantProcessor>();
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
