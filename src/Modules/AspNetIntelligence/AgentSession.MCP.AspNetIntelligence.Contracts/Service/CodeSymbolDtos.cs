namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record CodeSymbolInfoDto(
    string Name, string Kind, string Namespace, string ContainingType, string Signature,
    string Accessibility, string Modifiers, string File, int Line, int Column, string SymbolKey)
{
    public string? Project { get; init; }
    public string? Assembly { get; init; }
    public string? MatchKind { get; init; }
    public string? DocumentationId { get; init; }
}

public sealed record CodeLocationDto(string File, int Line, int Column, string? LineText);

public sealed record CodeCallerDto(string SymbolName, string File, int Line, int Column, string? LineText);

public sealed record CodeSymbolTreeDto(
    CodeSymbolInfoDto Symbol,
    CodeLocationDto? Declaration,
    IReadOnlyList<CodeLocationDto> References,
    IReadOnlyList<CodeLocationDto> Implementations,
    IReadOnlyList<CodeLocationDto> Overrides,
    IReadOnlyList<CodeLocationDto> DerivedTypes,
    IReadOnlyList<CodeCallerDto> Callers,
    IReadOnlyList<CodeLocationDto> Callees,
    IReadOnlyList<string> BaseTypes,
    IReadOnlyList<string> Interfaces,
    IReadOnlyList<CodeLocationDto> PartialDeclarations,
    IReadOnlyList<string> Warnings);