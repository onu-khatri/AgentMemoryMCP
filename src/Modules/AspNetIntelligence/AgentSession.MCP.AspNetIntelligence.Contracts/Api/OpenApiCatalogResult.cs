namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public sealed record OpenApiCatalogResult(
    IReadOnlyList<OpenApiDocumentInfo> Documents,
    IReadOnlyList<string> Errors)
{
    public static OpenApiCatalogResult Empty() => new([], []);
}