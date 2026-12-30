namespace AgentSession.MCP.AspNetIntelligence.Contracts.Testing;

public sealed record ApiExecutionResultDto(
    string Mode,
    bool DryRun,
    string Method,
    string Route,
    string? ResolvedPath,
    int? StatusCode,
    string? Body,
    bool Truncated,
    long? ElapsedMs,
    IReadOnlyDictionary<string, string>? ResponseHeaders,
    IReadOnlyList<string> HeaderNames,
    string? ContentType,
    bool HasBody,
    bool BaseUrlConfigured,
    string? ResponseContentType = null,
    string? ResponseKind = null,
    IReadOnlyList<ApiResponseFileDto>? ResponseFiles = null,
    IReadOnlyList<ApiResponsePartDto>? ResponseParts = null,
    string? ResponseBodyBase64 = null);
