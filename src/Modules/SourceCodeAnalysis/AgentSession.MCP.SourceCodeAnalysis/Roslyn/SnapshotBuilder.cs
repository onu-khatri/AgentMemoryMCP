using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Builds and persists one snapshot fragment set. This runs in the dedicated warm-up process so
/// the long-lived stdio host never holds the compilation graph in memory.
/// </summary>
public sealed class SnapshotBuilder(
    SolutionWorkspace workspace,
    AnalysisReadinessService readiness,
    CodeSearchService codeSearch,
    SnapshotFragmentStore fragments,
    IOptions<SourceCodeAnalysisOptions> options,
    TimeProvider timeProvider,
    ILogger<SnapshotBuilder> logger)
{
    public async Task<DateTimeOffset> BuildAsync(
        string snapshotId,
        DateTimeOffset startedAt,
        string reason,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(Math.Clamp(settings.MaxWarmupDurationMinutes, 1, 240)));

        await workspace.PreloadAsync(timeout.Token).ConfigureAwait(false);
        var readinessDto = await readiness.GetAsync(timeout.Token).ConfigureAwait(false);

        var completedAt = timeProvider.GetUtcNow();
        if (fragments.Enabled)
        {
            var projects = new ProjectFragment(
                snapshotId,
                workspace.GetProjectInfos().Select(p => new ProjectFragmentEntry(
                    p.Info.Name,
                    p.Info.AssemblyName ?? p.Info.Name,
                    p.Info.CompilationOptions?.OutputKind == Microsoft.CodeAnalysis.OutputKind.ConsoleApplication ? "Exe" : "Library",
                    p.TargetFramework,
                    p.Info.FilePath,
                    p.ProjectReferencePaths)).ToList(),
                workspace.EnumerateSourceFiles().ToList());

            var symbols = await codeSearch.BuildSymbolFragmentAsync(timeout.Token, snapshotId).ConfigureAwait(false);
            var records = new List<FragmentRecord>
            {
                fragments.SaveProjects(snapshotId, projects),
                fragments.SaveReadiness(snapshotId, readinessDto),
                fragments.SaveSymbols(snapshotId, symbols),
            };

            completedAt = timeProvider.GetUtcNow();
            fragments.WriteManifest(new SnapshotManifest(
                SnapshotFragmentStore.CurrentSchemaVersion,
                snapshotId,
                startedAt,
                completedAt,
                "ready",
                records));
            fragments.PruneSnapshots();

            logger.LogInformation(
                "source-code-analysis warmup completed ({Reason}); snapshot '{SnapshotId}' persisted in {FragmentCount} fragment(s)",
                reason,
                snapshotId,
                records.Count);
        }
        else
        {
            logger.LogInformation(
                "source-code-analysis warmup completed ({Reason}); fragments are disabled",
                reason);
        }

        return completedAt;
    }
}

public interface IWarmupExecutor
{
    Task<DateTimeOffset> ExecuteAsync(
        string snapshotId,
        DateTimeOffset startedAt,
        string reason,
        CancellationToken cancellationToken);
}

public sealed class InProcessWarmupExecutor(SnapshotBuilder builder) : IWarmupExecutor
{
    public Task<DateTimeOffset> ExecuteAsync(
        string snapshotId,
        DateTimeOffset startedAt,
        string reason,
        CancellationToken cancellationToken) =>
        builder.BuildAsync(snapshotId, startedAt, reason, cancellationToken);
}
