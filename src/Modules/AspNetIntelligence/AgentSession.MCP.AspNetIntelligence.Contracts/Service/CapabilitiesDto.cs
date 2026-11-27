namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record CapabilitiesDto(string Name, string Version, IReadOnlyList<string> Modules);