namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record OpenApiDocumentInfo(string Name, Microsoft.OpenApi.Models.OpenApiDocument Document, IReadOnlyList<string> Diagnostics);