using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Single-flight warmup orchestration. A warmup runs at most once per snapshot per
/// <see cref="SourceCodeAnalysisOptions.WarmupIntervalHours"/>, force requests are blocked by an
/// in-progress guard and a cooldown, and memory is released after the snapshot is persisted.
/// The heavy build is delegated to an <see cref="IWarmupExecutor"/>.
/// </summary>
public sealed class WarmupCoordinator(
    SolutionWorkspace workspace,
    IWarmupExecutor executor,
    SnapshotFragmentStore fragments,
    MemoryReleaseController memory,
    AnalysisWarmupState state,
    IOptions<SourceCodeAnalysisOptions> options,
    TimeProvider timeProvider,
    ILogger<WarmupCoordinator> logger)
{
    private readonly SolutionWorkspace _workspace = workspace;
    private readonly IWarmupExecutor _executor = executor;
    private readonly SnapshotFragmentStore _fragments = fragments;
    private readonly MemoryReleaseController _memory = memory;
    private readonly AnalysisWarmupState _state = state;
    private readonly SourceCodeAnalysisOptions _options = options.Value;
    private readonly TimeProvider _time = timeProvider;
    private readonly ILogger<WarmupCoordinator> _logger = logger;
    private readonly object _gate = new();

    private Task? _current;
    private DateTimeOffset? _lastCompletedAtUtc;

    public Task<WarmupOperationResultDto> ForceAsync(bool bypassCooldown, CancellationToken cancellationToken)
    {
        var snapshotId = _workspace.GetSnapshotId();
        var now = _time.GetUtcNow();
        var last = GetLastCompleted();

        lock (_gate)
        {
            if (_current is { IsCompleted: false })
                return Task.FromResult(InProgress(snapshotId, last));

            if (!bypassCooldown && last is { } completed)
            {
                var cooldown = TimeSpan.FromMinutes(Math.Clamp(_options.MinimumForceWarmupCooldownMinutes, 1, 24 * 60));
                var nextAllowed = completed.Add(cooldown);
                if (now < nextAllowed)
                    return Task.FromResult(Cooldown(snapshotId, completed, nextAllowed, now));
            }

            var startedAt = now;
            _current = Task.Run(() => RunWarmupAsync(snapshotId, startedAt, "force", CancellationToken.None));
            return Task.FromResult(new WarmupOperationResultDto(
                WarmupOperationStatuses.Started,
                snapshotId,
                startedAt,
                null,
                last,
                null,
                RetryAfterSeconds,
                $"Warm-up started for snapshot '{snapshotId}'."));
        }
    }

    public async Task RunScheduledAsync(CancellationToken cancellationToken)
    {
        var snapshotId = _workspace.GetSnapshotId();
        var now = _time.GetUtcNow();
        var manifest = _fragments.TryReadManifest();

        var withinInterval = manifest is not null
                             && string.Equals(manifest.SnapshotId, snapshotId, StringComparison.Ordinal)
                             && manifest.WarmupCompletedAtUtc is { } completed
                             && now - completed < TimeSpan.FromHours(IntervalHours);

        if (withinInterval)
        {
            AdoptPersisted(manifest!.WarmupCompletedAtUtc!.Value);
            _logger.LogInformation(
                "source-code-analysis warmup skipped; snapshot '{SnapshotId}' was warmed at {CompletedAtUtc}",
                snapshotId,
                manifest.WarmupCompletedAtUtc);
            return;
        }

        Task? task;
        lock (_gate)
        {
            if (_current is { IsCompleted: false })
                return;
            var startedAt = now;
            task = Task.Run(() => RunWarmupAsync(snapshotId, startedAt, "scheduled", CancellationToken.None));
            _current = task;
        }

        await task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task RunWarmupAsync(string snapshotId, DateTimeOffset startedAt, string reason, CancellationToken cancellationToken)
    {
        var retryAfter = RetryAfterSeconds;
        _state.MarkWarming(retryAfter);

        try
        {
            var completedAt = await _executor.ExecuteAsync(snapshotId, startedAt, reason, cancellationToken).ConfigureAwait(false);
            _lastCompletedAtUtc = completedAt;

            if (_options.ReleaseMemoryAfterWarmup)
            {
                _memory.ReleaseAll();
                _state.MarkPersisted(completedAt);
            }
            else
            {
                _state.MarkReady(completedAt);
            }
        }
        catch (OperationCanceledException)
        {
            _state.MarkDegraded("warm-up was cancelled or exceeded the configured timeout", retryAfter);
            _logger.LogWarning("source-code-analysis warmup cancelled or timed out");
        }
        catch (Exception ex)
        {
            _state.MarkDegraded(ex.Message, retryAfter);
            _logger.LogWarning(ex, "source-code-analysis warmup failed; tools will return an analysis_warming retry hint");
        }
    }

    private void AdoptPersisted(DateTimeOffset completedAt)
    {
        _lastCompletedAtUtc = completedAt;
        if (_options.ReleaseMemoryAfterWarmup)
        {
            _memory.ReleaseAll();
            _state.MarkPersisted(completedAt);
        }
        else
        {
            _state.MarkReady(completedAt);
        }
    }

    private DateTimeOffset? GetLastCompleted()
    {
        var persisted = _fragments.TryReadManifest()?.WarmupCompletedAtUtc;
        if (persisted is null)
            return _lastCompletedAtUtc;
        if (_lastCompletedAtUtc is null)
            return persisted;
        return persisted > _lastCompletedAtUtc ? persisted : _lastCompletedAtUtc;
    }

    private int IntervalHours => Math.Clamp(_options.WarmupIntervalHours, 1, 24 * 30);

    private int RetryAfterSeconds => Math.Clamp(_options.WarmupRetryAfterSeconds, 5, 600);

    private WarmupOperationResultDto InProgress(string snapshotId, DateTimeOffset? last) =>
        new(
            WarmupOperationStatuses.InProgress,
            snapshotId,
            null,
            null,
            last,
            null,
            RetryAfterSeconds,
            $"A warm-up is already running for snapshot '{snapshotId}'; wait about {RetryAfterSeconds}s before retrying.");

    private WarmupOperationResultDto Cooldown(string snapshotId, DateTimeOffset completedAt, DateTimeOffset nextAllowed, DateTimeOffset now) =>
        new(
            WarmupOperationStatuses.Cooldown,
            snapshotId,
            null,
            null,
            completedAt,
            nextAllowed,
            (int)Math.Clamp(Math.Ceiling((nextAllowed - now).TotalSeconds), 1, 600),
            $"Last warm-up completed at {completedAt:O}; the next force warm-up is allowed at {nextAllowed:O}.");
}
