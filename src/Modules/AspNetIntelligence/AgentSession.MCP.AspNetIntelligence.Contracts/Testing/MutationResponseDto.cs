namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record MutationResponseDto(int StatusCode, string Body, bool BodyTruncated, long ResponseMilliseconds, string? Warning);