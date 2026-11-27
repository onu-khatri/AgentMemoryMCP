namespace AgentSession.MCP.SourceCodeAnalysis.Configuration;

/// <summary>
/// Runtime cache/warmup behavior. Warmup is scheduled once per <see cref="WarmupIntervalHours"/>
/// and the live Roslyn workspace is released afterwards so the host keeps a low idle footprint.
/// </summary>
public sealed class SourceCodeAnalysisOptions
{
    public const string Section = "SourceCodeAnalysis";

    /// <summary>Legacy refresh interval retained for configuration compatibility; warmup now uses <see cref="WarmupIntervalHours"/>.</summary>
    public int RefreshIntervalMinutes { get; set; } = 15;

    /// <summary>Approximate retry hint returned while a cold-start warmup is still running.</summary>
    public int WarmupRetryAfterSeconds { get; set; } = 30;

    /// <summary>Maximum wait for the workspace lock before returning an analysis_warming hint.</summary>
    public int WorkspaceLockTimeoutSeconds { get; set; } = 5;

    /// <summary>Hours between scheduled warmups. Clamped to 1 hour minimum and 30 days maximum.</summary>
    public int WarmupIntervalHours { get; set; } = 24;

    /// <summary>Minutes a force-warmup request is blocked after the previous successful warmup.</summary>
    public int MinimumForceWarmupCooldownMinutes { get; set; } = 30;

    /// <summary>Maximum wall-clock duration of a single warmup before it is cancelled.</summary>
    public int MaxWarmupDurationMinutes { get; set; } = 30;

    /// <summary>When true, the live Roslyn workspace is released immediately after warmup.</summary>
    public bool ReleaseMemoryAfterWarmup { get; set; } = true;

    /// <summary>When true, a compacting GC runs after an explicit release.</summary>
    public bool ForceGcAfterRelease { get; set; } = true;

    /// <summary>Minutes after which unused analysis artifacts are released by the memory governor.</summary>
    public int IdleReleaseMinutes { get; set; } = 5;

    /// <summary>Seconds between memory governor reclaim passes.</summary>
    public int MemoryReclaimIntervalSeconds { get; set; } = 30;

    /// <summary>Enables the background memory governor.</summary>
    public bool MemoryGovernorEnabled { get; set; } = true;

    /// <summary>Process working-set ceiling in MB. 0 selects an automatic threshold.</summary>
    public long MemoryHighWatermarkMb { get; set; }

    /// <summary>Total estimated analysis cache ceiling in MB before LRU eviction starts.</summary>
    public long MaxCachedAnalysisMb { get; set; } = 256;

    /// <summary>Persists analysis artifacts as fragments so tools can answer without a live compilation.</summary>
    public bool EnableSnapshotFragments { get; set; } = true;

    /// <summary>Number of most recent snapshot fragment folders retained on disk.</summary>
    public int SnapshotFragmentRetention { get; set; } = 3;

    /// <summary>Seconds the solution fingerprint is cached before the file tree is walked again.</summary>
    public int FingerprintCacheSeconds { get; set; } = 5;
}
