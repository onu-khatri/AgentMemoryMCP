namespace AgentSession.MCP.Core.Relational;

public sealed record IndexDto(string Name, IReadOnlyList<string> Columns, bool IsUnique, string? Filter);