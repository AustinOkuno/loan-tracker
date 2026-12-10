namespace LoanTracker.Api.Hosting;

using LoanTracker.Infrastructure.Coverage;
using Microsoft.Extensions.Options;

public sealed class CoverageReevaluationOptions
{
    public const string SectionName = "CoverageReevaluation";

    public bool Enabled { get; set; } = true;

    /// <summary>Delay before the first run, so a freshly started instance catches up without slowing startup.</summary>
    public TimeSpan StartupDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan Interval { get; set; } = TimeSpan.FromDays(1);
}

/// <summary>
/// Refreshes every loan's denormalized coverage status shortly after startup and then daily, because
/// statuses change with the calendar even when no new file arrives.
/// </summary>
internal sealed partial class CoverageReevaluationJob(
    IServiceScopeFactory scopes,
    IOptions<CoverageReevaluationOptions> options,
    TimeProvider timeProvider,
    ILogger<CoverageReevaluationJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            LogDisabled(logger);
            return;
        }

        try
        {
            await Task.Delay(settings.StartupDelay, timeProvider, stoppingToken);
            using var timer = new PeriodicTimer(settings.Interval, timeProvider);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is shutting down.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<CoverageReevaluationService>().ReevaluateAllAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed run must not stop the schedule; the next tick retries.
            LogFailed(logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Daily coverage re-evaluation is disabled")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Coverage re-evaluation run failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
