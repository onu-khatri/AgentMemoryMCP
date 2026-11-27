namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record ParameterDto(string Name, string Location, bool Required, string? SchemaType);