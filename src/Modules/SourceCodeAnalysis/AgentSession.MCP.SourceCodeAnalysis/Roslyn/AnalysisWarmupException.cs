namespace AgentSession.MCP.SourceCodeAnalysis.Roslyn;

/// <summary>
/// Raised when a caller cannot acquire the workspace/readiness cache within the configured wait
/// budget. The MCP surface translates this into an <c>analysis_warming</c> retry hint.
/// </summary>
public sealed class AnalysisWarmupException(string operation, int retryAfterSeconds)
    : Exception($"{operation} is warming; retry after about {Math.Clamp(retryAfterSeconds, 5, 600)}s")
{
    public string Operation { get; } = operation;
    public int RetryAfterSeconds { get; } = Math.Clamp(retryAfterSeconds, 5, 600);
}
