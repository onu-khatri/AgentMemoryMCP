namespace AgentSession.MCP.Hosting;

/// <summary>
/// Shared stdio-host options (transport-agnostic): shutdown timeout and per-capability
/// rate limiting. Ported from the former HTTP host's <c>HostOptions</c>, dropping the
/// HTTP-only endpoint and local-bearer shape (stdio uses a single process identity).
/// </summary>
public sealed class HostingOptions
{
    public const string SectionName = "Host";

    public int ShutdownTimeoutSeconds { get; set; } = 10;
    public int RateLimitPermitLimit { get; set; } = 32;
    public int RateLimitQueueLimit { get; set; } = 64;
    public int RateLimitWindowSeconds { get; set; } = 1;

    public static bool IsValid(HostingOptions? options) =>
        options is not null
        && options.ShutdownTimeoutSeconds is > 0 and <= 300
        && options.RateLimitPermitLimit is > 0 and <= 10000
        && options.RateLimitQueueLimit is >= 0 and <= 10000
        && options.RateLimitWindowSeconds is > 0 and <= 60;
}