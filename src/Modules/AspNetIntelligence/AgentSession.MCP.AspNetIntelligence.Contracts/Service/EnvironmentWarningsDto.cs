namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record EnvironmentWarningsDto(
    bool AppReachable,
    bool SwaggerReachable,
    bool SqlReachable,
    bool TestDatabaseConfirmed,
    IReadOnlyList<string> Warnings);