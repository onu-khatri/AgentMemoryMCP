namespace AgentSession.MCP.AspNetIntelligence.Security;

/// <summary>
/// Retrieves a bearer token at runtime from a project-configured endpoint. Returns null when the provider is not
/// configured or the fetch fails, so callers can fall back to static auth defaults.
/// </summary>
public interface ITokenProvider
{
    bool IsConfigured { get; }

    Task<string?> GetTokenAsync(CancellationToken ct);
}