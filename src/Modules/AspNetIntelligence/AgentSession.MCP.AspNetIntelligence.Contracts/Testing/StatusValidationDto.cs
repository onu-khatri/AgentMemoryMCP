namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record StatusValidationDto(bool Passed, int Expected, int Actual, string Message);