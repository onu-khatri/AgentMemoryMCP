namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public sealed record RouteDriftPageDto(
    int TotalCount,
    int Offset,
    int Limit,
    string? Severity,
    IReadOnlyList<DifferenceDto> Items);
