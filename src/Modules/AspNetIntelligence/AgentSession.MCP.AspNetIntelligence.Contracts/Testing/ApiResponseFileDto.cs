namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record ApiResponseFileDto(
    string Path,
    string Name,
    string? FileName,
    string? ContentType,
    IReadOnlyDictionary<string, string>? Headers,
    long SizeBytes);
