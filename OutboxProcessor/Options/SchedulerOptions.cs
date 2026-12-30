namespace OutboxProcessor.Options;

public sealed class SchedulerOptions
{
    public const string SectionName = "Scheduler";

    public int WorkerCount { get; set; } = 10;
    public int BatchSize { get; set; } = 100;
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(240);
    public TimeSpan ClaimDuration { get; set; } = TimeSpan.FromSeconds(180);
    public TimeSpan IdleDelay { get; set; } = TimeSpan.FromSeconds(1);
}
