namespace AgentSession.MCP.Core.Relational;

public sealed record RelationalTableDto(
    string Schema, string Name, string Kind, IReadOnlyList<string> EntityTypes,
    IReadOnlyList<ColumnDto> Columns, PrimaryKeyDto? PrimaryKey,
    IReadOnlyList<ForeignKeyDto> ForeignKeys, IReadOnlyList<IndexDto> Indexes);