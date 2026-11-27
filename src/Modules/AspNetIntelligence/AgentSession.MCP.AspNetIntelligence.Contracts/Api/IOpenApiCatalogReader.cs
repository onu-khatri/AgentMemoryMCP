namespace AgentSession.MCP.AspNetIntelligence.Contracts.Api;

public interface IOpenApiCatalogReader
{
    Task<OpenApiCatalogResult> LoadDocumentsAsync(CancellationToken ct);
}