namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record ServerInfoDto(
    string Name,
    string Version,
    IReadOnlyList<string> Modules,
    EnvironmentWarningsDto Environment,
    SecurityPolicyDto SecurityPolicy);
