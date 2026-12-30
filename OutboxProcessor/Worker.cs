using Microsoft.Extensions.Options;
using OutboxProcessor.Options;
using OutboxProcessor.Processing;
using OutboxProcessor.Tenants;

namespace OutboxProcessor;

public sealed class Worker(
    ITenantScheduler scheduler,
    ITenantProcessor processor,
    IOptions<SchedulerOptions> options,
    ILogger<Worker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Starting {WorkerCount} workers", options.Value.WorkerCount);

        var workers = Enumerable.Range(1, options.Value.WorkerCount)
            .Select(workerId => RunAsync(workerId, stoppingToken));

        return Task.WhenAll(workers);
    }

    private async Task RunAsync(int workerId, CancellationToken stoppingToken)
    {
        // Identifies this loop in leased_by (VARCHAR(128)), across machines.
        var worker = $"{Environment.MachineName}-{workerId}";

        logger.LogInformation("Worker {Worker} started", worker);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = options.Value.IdleDelay;
            try
            {
                var lease = await scheduler.ClaimAsync(worker, stoppingToken);
                if (lease is not null)
                {
                    await ProcessAsync(lease, stoppingToken);
                    delay = TimeSpan.Zero;
                }
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Worker {WorkerId} failed", workerId);
            }

            await Task.Delay(delay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ProcessAsync(TenantLease lease, CancellationToken stoppingToken)
    {
        var rows = 0;
        var failed = false;
        try
        {
            rows = await processor.ProcessAsync(lease, stoppingToken);
        }
        catch (Exception) when (!stoppingToken.IsCancellationRequested)
        {
            failed = true;
            throw;
        }
        finally
        {
            await ReleaseAsync(lease, rows, failed);
        }
    }

    private async Task ReleaseAsync(TenantLease lease, int rows, bool failed)
    {
        try
        {
            await scheduler.ReleaseAsync(lease, rows, failed, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Swallowed so it cannot hide a processing error. The lease expires by itself.
            logger.LogError(ex, "Failed to release tenant {TenantId}", lease.Tenant.Id);
        }
    }
}
