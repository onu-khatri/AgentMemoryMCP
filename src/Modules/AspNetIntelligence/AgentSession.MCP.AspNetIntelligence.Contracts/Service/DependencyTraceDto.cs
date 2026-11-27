namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record DependencyTraceDto(
    string Controller,
    string? Action,
    IReadOnlyList<string> Services,
    IReadOnlyList<string> Repositories,
    IReadOnlyList<string> Entities,
    IReadOnlyList<string> Tables,
    string Confidence,
    IReadOnlyList<string> Evidence);