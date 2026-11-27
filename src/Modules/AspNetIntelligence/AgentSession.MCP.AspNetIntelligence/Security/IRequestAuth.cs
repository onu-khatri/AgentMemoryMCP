namespace AgentSession.MCP.AspNetIntelligence.Security;

/// <summary>
/// Resolves the effective request headers/cookies for a target-app call (configured defaults merged with
/// call-time key-value pairs) and reports any missing mandatory headers.
/// </summary>
public interface IRequestAuth
{
    ResolvedAuth Resolve(Dictionary<string, string>? headers = null, Dictionary<string, string>? cookies = null);

    Task<ResolvedAuth> ResolveAsync(CancellationToken ct = default);

    Task<ResolvedAuth> ResolveAsync(
        Dictionary<string, string>? headers,
        Dictionary<string, string>? cookies,
        CancellationToken ct = default);
}

public sealed record ResolvedAuth(
    Dictionary<string, string> Headers,
    Dictionary<string, string> Cookies,
    string? Error);