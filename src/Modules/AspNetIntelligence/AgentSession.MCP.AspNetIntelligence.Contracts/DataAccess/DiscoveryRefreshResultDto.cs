namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record DiscoveryRefreshResultDto(
    string Scope,
    int Invalidated,
    IReadOnlyList<FingerprintEntryDto> Sources,
    DateTimeOffset RefreshedAtUtc);
