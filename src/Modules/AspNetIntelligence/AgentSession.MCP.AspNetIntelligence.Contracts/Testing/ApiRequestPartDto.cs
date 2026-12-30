namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record ApiRequestPartDto(
    string Name,
    string? Value = null,
    string? FileName = null,
    string? FileContentType = null,
    string? ContentBase64 = null);
