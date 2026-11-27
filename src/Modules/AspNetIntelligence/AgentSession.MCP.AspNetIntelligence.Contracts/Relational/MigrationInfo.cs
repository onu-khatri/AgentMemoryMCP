namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public sealed record MigrationInfo(string Id, string ClassName, bool HasDesignerModel, string? DbContext);