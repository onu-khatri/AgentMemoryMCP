namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record SchemaInfoDto(string Name, string? Type, string? Reference, IReadOnlyList<SchemaPropertyDto> Properties);