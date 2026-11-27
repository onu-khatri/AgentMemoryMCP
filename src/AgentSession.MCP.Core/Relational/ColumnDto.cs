namespace AgentSession.MCP.Core.Relational;

public sealed record ColumnDto(
    string StoreColumnName, IReadOnlyList<string> MappedPropertyNames, string ClrType, string StoreType,
    bool Nullable, int? MaxLength, int? Precision, int? Scale, string? DefaultValueSql,
    string? ComputedColumnSql, string Generation, bool ConcurrencyToken);