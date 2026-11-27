namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record ApiOperationDto(string Document, string OperationId, string Method, string Route,
    string? Controller, string? Action, IReadOnlyList<string> Tags, IReadOnlyList<ParameterDto> Parameters,
    RequestBodyDto? RequestBody, IReadOnlyList<ResponseDto> Responses, IReadOnlyList<string> Security,
    bool Deprecated, bool RuntimeMatched);