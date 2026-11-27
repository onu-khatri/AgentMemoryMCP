namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record OpenApiSchemaResultDto(
    IReadOnlyList<string> Names,
    SchemaInfoDto? Schema,
    bool InlineSchemasOnly);
