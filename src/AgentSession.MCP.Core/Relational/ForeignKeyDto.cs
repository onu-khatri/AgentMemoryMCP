namespace AgentSession.MCP.Core.Relational;

public sealed record ForeignKeyDto(string Name, IReadOnlyList<string> Columns, string PrincipalSchema,
    string PrincipalTable, IReadOnlyList<string> PrincipalColumns, string DeleteBehavior);