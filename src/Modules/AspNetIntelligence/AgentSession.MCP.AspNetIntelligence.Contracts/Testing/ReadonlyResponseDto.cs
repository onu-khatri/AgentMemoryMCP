namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record ReadonlyResponseDto(int StatusCode, string Body, bool Truncated);