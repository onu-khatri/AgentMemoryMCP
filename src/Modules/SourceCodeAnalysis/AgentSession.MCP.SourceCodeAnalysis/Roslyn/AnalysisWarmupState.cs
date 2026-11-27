using AgentSession.MCP.SourceCodeAnalysis.Contracts;

namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

public enum WarmupStatus
{
    Unmanaged,
    Warming,
    Ready,
    ReadyPersisted,
    Degraded
}

public sealed record WarmupSnapshot(
    WarmupStatus Status,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? ReadyAtUtc,
    string? Error,
    int RetryAfterSeconds,
    DateTimeOffset? LastCompletedAtUtc = null)
{
    public bool IsReady => Status is WarmupStatus.Unmanaged or WarmupStatus.Ready or WarmupStatus.ReadyPersisted;
}

/// <summary>
/// Single source of truth for host-managed cold-start/refresh state. Uses Monitor explicitly because
/// callers need a short, non-blocking readiness check while a long warmup is running.
/// </summary>
public sealed class AnalysisWarmupState
{
    private readonly object _gate = new();
    private WarmupSnapshot _snapshot = new(WarmupStatus.Unmanaged, null, null, null, 30);

    public void MarkWarming(int retryAfterSeconds)
    {
        Monitor.Enter(_gate);
        try
        {
            _snapshot = new WarmupSnapshot(
                WarmupStatus.Warming,
                DateTimeOffset.UtcNow,
                _snapshot.ReadyAtUtc,
                null,
                Math.Clamp(retryAfterSeconds, 5, 600),
                _snapshot.LastCompletedAtUtc);
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public void MarkReady() => MarkReady(DateTimeOffset.UtcNow);

    public void MarkReady(DateTimeOffset completedAtUtc)
    {
        Monitor.Enter(_gate);
        try
        {
            _snapshot = _snapshot with
            {
                Status = WarmupStatus.Ready,
                ReadyAtUtc = DateTimeOffset.UtcNow,
                Error = null,
                LastCompletedAtUtc = completedAtUtc
            };
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public void MarkPersisted(DateTimeOffset completedAtUtc)
    {
        Monitor.Enter(_gate);
        try
        {
            _snapshot = _snapshot with
            {
                Status = WarmupStatus.ReadyPersisted,
                ReadyAtUtc = DateTimeOffset.UtcNow,
                Error = null,
                LastCompletedAtUtc = completedAtUtc
            };
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public void MarkDegraded(string error, int retryAfterSeconds)
    {
        Monitor.Enter(_gate);
        try
        {
            _snapshot = _snapshot with
            {
                Status = WarmupStatus.Degraded,
                Error = error,
                RetryAfterSeconds = Math.Clamp(retryAfterSeconds, 5, 600)
            };
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public WarmupSnapshot Get()
    {
        Monitor.Enter(_gate);
        try
        {
            return _snapshot;
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public bool TryGetReady(out WarmupSnapshot snapshot)
    {
        Monitor.Enter(_gate);
        try
        {
            snapshot = _snapshot;
            return _snapshot.IsReady;
        }
        finally
        {
            Monitor.Exit(_gate);
        }
    }

    public string BuildRetryMessage(string tool)
    {
        var snapshot = Get();
        var seconds = Math.Clamp(snapshot.RetryAfterSeconds, 5, 600);
        var reason = snapshot.Status == WarmupStatus.Warming
            ? "workspace/readiness cache is warming"
            : $"workspace/readiness cache is degraded: {snapshot.Error}";
        return $"{tool} is temporarily unavailable: {reason}. Retry after about {seconds}s; the server keeps warming in the background.";
    }
}
