namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record ResponseDto(string StatusCode, IReadOnlyList<string> ContentTypes, string? SchemaType, string? SchemaName);
