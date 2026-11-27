namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public sealed record SchemaComparisonResultDto(
    IReadOnlyList<DifferenceDto> Differences,
    int TablesCompared,
    int ColumnsCompared,
    IReadOnlyList<string> Sources,
    string? Schema,
    string? Table);
