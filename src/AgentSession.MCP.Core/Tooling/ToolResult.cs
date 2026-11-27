namespace AgentSession.MCP.Core.Tooling;

public sealed class ToolResult<T>
{
    public T? Data { get; init; }

    public required string Source { get; init; }

    public string? SourceId { get; init; }

    public string Confidence { get; init; } = "high";

    public string? Status { get; init; }

    public string? SnapshotId { get; init; }

    public string? ContextId { get; init; }

    public DateTimeOffset ObservedAtUtc { get; init; } = DateTimeOffset.UtcNow;

    public string? Fingerprint { get; init; }

    public string? DatabaseIdentity { get; init; }

    public bool Truncated { get; init; }

    public string? NextPageToken { get; init; }

    public List<string> Warnings { get; init; } = [];

    public ToolError? Error { get; init; }

    public static ToolResult<T> Ok(T? data, string source, string? sourceId = null, string? fingerprint = null,
        string? databaseIdentity = null, bool truncated = false, string? nextPageToken = null,
        IReadOnlyList<string>? warnings = null, string confidence = "high",
        string status = "ok", string? snapshotId = null) =>
        new()
        {
            Data = data,
            Source = source,
            SourceId = sourceId,
            Confidence = confidence,
            Status = status,
            SnapshotId = snapshotId,
            Fingerprint = fingerprint,
            DatabaseIdentity = databaseIdentity,
            Truncated = truncated,
            NextPageToken = nextPageToken,
            Warnings = warnings is null ? [] : [.. warnings]
        };

    public static ToolResult<T> Fail(string code, string message, string source, string confidence = "high") =>
        new() { Source = source, Confidence = confidence, Status = "error", Error = new ToolError(code, message) };
}