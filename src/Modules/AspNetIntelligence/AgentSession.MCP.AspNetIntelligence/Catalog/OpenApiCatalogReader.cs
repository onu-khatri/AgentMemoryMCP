using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using Microsoft.OpenApi.Models;
using Microsoft.OpenApi.Readers;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Catalog;

public sealed class OpenApiCatalogReader(IOptions<TargetAppOptions> options, IHttpClientFactory httpClientFactory) : IOpenApiCatalogReader
{
    private readonly TargetAppOptions _options = options.Value;
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;

    public async Task<OpenApiCatalogResult> LoadDocumentsAsync(CancellationToken ct)
    {
        var documents = new List<OpenApiDocumentInfo>();
        var errors = new List<string>();
        foreach (var group in _options.SwaggerGroups)
        {
            var (document, error) = await ReadDocumentAsync(group, ct);
            if (document is not null)
            {
                documents.Add(document);
            }

            if (error is not null)
            {
                errors.Add(error);
            }
        }

        return new OpenApiCatalogResult(documents, errors);
    }

    private async Task<(OpenApiDocumentInfo? Document, string? Error)> ReadDocumentAsync(string group, CancellationToken ct)
    {
        try
        {
            var url = $"{_options.SwaggerBaseUrl.TrimEnd('/')}/{group}/swagger.json";
            using var http = _httpClientFactory.CreateClient("swagger");
            using var stream = await http.GetStreamAsync(url, ct);
            var doc = new OpenApiStreamReader().Read(stream, out var diagnostic);
            return (new OpenApiDocumentInfo(group, doc, diagnostic.Errors.Select(e => e.Message).ToList()), null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (null, $"Swagger document '{group}' failed to load: {ExceptionDetails.Format(ex)}");
        }
    }
}