namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record ApiResponsePartDto(
    string Name,
    string? FileName,
    string? ContentType,
    IReadOnlyDictionary<string, string>? Headers,
    long SizeBytes,
    string? Content,
    string? FilePath,
    string? ContentBase64);
