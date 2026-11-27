using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysisHost;

/// <summary>
/// Warms the workspace and readiness cache at host start, then refreshes them periodically. The
/// refresh interval is configuration-driven and clamped to at least 15 minutes. While a warmup is
/// running, tools return an explicit retry hint instead of blocking on a long compilation.
/// </summary>
public sealed class SourceCodeAnalysisWarmupService(
    SolutionWorkspace workspace,
    AnalysisReadinessService readiness,
    AnalysisWarmupState warmupState,
    IOptions<SourceCodeAnalysisOptions> options,
    ILogger<SourceCodeAnalysisWarmupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        var refreshMinutes = Math.Max(15, settings.RefreshIntervalMinutes);
        var retryAfter = Math.Clamp(settings.WarmupRetryAfterSeconds, 5, 600);

        while (!stoppingToken.IsCancellationRequested)
        {
            warmupState.MarkWarming(retryAfter);
            try
            {
                await workspace.PreloadAsync(stoppingToken).ConfigureAwait(false);
                await readiness.GetAsync(stoppingToken).ConfigureAwait(false);
                warmupState.MarkReady();
                logger.LogInformation(
                    "source-code-analysis cache warmed; next refresh in {RefreshMinutes} minutes",
                    refreshMinutes);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                warmupState.MarkDegraded(ex.Message, retryAfter);
                logger.LogWarning(ex,
                    "source-code-analysis warmup failed; tools will return an analysis_warming retry hint");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(refreshMinutes), stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
