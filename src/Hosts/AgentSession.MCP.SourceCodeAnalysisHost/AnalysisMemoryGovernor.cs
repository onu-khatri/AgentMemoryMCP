using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysisHost;

/// <summary>
/// Background memory governor. Every reclaim pass releases unused analysis artifacts in
/// least-recently-used order and applies an optional compacting collection. This keeps the stdio
/// host at a low idle footprint between request bursts.
/// </summary>
public sealed class AnalysisMemoryGovernor(
    AnalysisMemoryRegistry registry,
    MemoryReleaseController releaseController,
    IOptions<SourceCodeAnalysisOptions> options,
    TimeProvider timeProvider,
    ILogger<AnalysisMemoryGovernor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.MemoryGovernorEnabled)
            return;

        var interval = TimeSpan.FromSeconds(Math.Clamp(options.Value.MemoryReclaimIntervalSeconds, 5, 3600));
        using var timer = new PeriodicTimer(interval, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    Reclaim();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "source-code-analysis memory governor reclaim pass failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private void Reclaim()
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        var idleBefore = now.AddMinutes(-Math.Max(1, settings.IdleReleaseMinutes));
        var released = registry.ReleaseIdle(idleBefore);

        var targetBytes = Math.Max(1, settings.MaxCachedAnalysisMb) * 1024L * 1024L;
        if (registry.TotalEstimatedBytes > targetBytes)
            released += registry.ReleaseLeastRecentlyUsed(targetBytes);

        var highWatermark = settings.MemoryHighWatermarkMb > 0
            ? settings.MemoryHighWatermarkMb
            : AutoHighWatermarkMb();

        while (highWatermark > 0 && CurrentWorkingSetMb() > highWatermark && registry.ReleaseOneLeastRecentlyUsed())
            released++;

        if (released > 0)
        {
            releaseController.Collect(somethingReleased: true);
            logger.LogInformation(
                "source-code-analysis memory governor released {ReleasedCount} artifact(s); working set now {WorkingSetMb} MB",
                released,
                CurrentWorkingSetMb());
        }
    }

    private static long CurrentWorkingSetMb() => Environment.WorkingSet / (1024L * 1024L);

    private static long AutoHighWatermarkMb()
    {
        var availableMb = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024L * 1024L);
        return Math.Max(256, availableMb / 10);
    }
}
