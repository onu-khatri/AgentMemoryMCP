using System.Net;
using System.Text;
using AgentSession.MCP.AspNetIntelligence.Caching;
using AgentSession.MCP.AspNetIntelligence.Capabilities;
using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class ApiSearchDispatchTests
{
    private const string SwaggerJson = """
        {
          "openapi": "3.0.0",
          "info": { "title": "test", "version": "1" },
          "paths": {
            "/api/loans": {
              "get": {
                "operationId": "GetLoans",
                "tags": [ "Loan" ],
                "parameters": [
                  { "name": "accessProfileId", "in": "query", "required": true, "schema": { "type": "integer" } }
                ],
                "responses": {
                  "200": {
                    "description": "ok",
                    "content": {
                      "application/json": {
                        "schema": { "$ref": "#/components/schemas/Loan" }
                      }
                    }
                  }
                }
              }
            }
          },
          "components": {
            "schemas": {
              "Loan": {
                "type": "object",
                "properties": {
                  "id": { "type": "integer" }
                }
              }
            }
          }
        }
        """;

    [Fact]
    public async Task SearchApiEndpoints_DispatchesByOperationIdMethodRouteAndPattern()
    {
        var sut = BuildSut();

        var byOperationId = await sut.SearchApiEndpoints(
            operationId: "GetLoans", pageSize: 25, page: 1, ct: CancellationToken.None);
        var byMethodRoute = await sut.SearchApiEndpoints(
            method: "GET", route: "/api/loans", pageSize: 25, page: 1, ct: CancellationToken.None);
        var byPattern = await sut.SearchApiEndpoints(
            patterns: "GET */loans", pageSize: 25, page: 1, ct: CancellationToken.None);
        var byQuery = await sut.SearchApiEndpoints(
            query: "GetLoans", pageSize: 25, page: 1, ct: CancellationToken.None);

        Assert.Single(byOperationId.Data!);
        Assert.Equal("GetLoans", byOperationId.Data![0].OperationId);
        Assert.Single(byMethodRoute.Data!);
        Assert.Equal("/api/loans", byMethodRoute.Data![0].Route);
        Assert.Single(byPattern.Data!);
        Assert.Single(byQuery.Data!);
    }

    [Fact]
    public async Task SearchApiEndpoints_UnknownOperationId_ReturnsEmptyList()
    {
        var sut = BuildSut();

        var result = await sut.SearchApiEndpoints(
            operationId: "Missing", pageSize: 25, page: 1, ct: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Empty(result.Data!);
    }

    [Fact]
    public async Task GetOpenApiSchema_ListsNamesAndResolvesName()
    {
        var sut = BuildSut();

        var list = await sut.GetOpenApiSchema("v1", null, CancellationToken.None);
        var resolved = await sut.GetOpenApiSchema("v1", "Loan", CancellationToken.None);

        Assert.Null(list.Error);
        Assert.Contains("Loan", list.Data!.Names);
        Assert.Null(list.Data.Schema);
        Assert.False(list.Data.InlineSchemasOnly);

        Assert.Null(resolved.Error);
        Assert.Equal("Loan", resolved.Data!.Schema!.Name);
        Assert.Equal("object", resolved.Data.Schema.Type);
    }

    private static ApiCapabilities BuildSut()
    {
        var options = Options.Create(new TargetAppOptions
        {
            SolutionRoot = Path.GetTempPath(),
            ControllersPath = "__no_controllers__",
            SwaggerBaseUrl = "https://test.local",
            SwaggerGroups = ["v1"]
        });

        return new ApiCapabilities(
            Options.Create(new McpServerOptions()),
            new OpenApiCatalogReader(options, new FakeHttpClientFactory()),
            new ControllerScanner(options),
            new RouteCatalog(),
            new EndpointPatternMatcher(),
            new DiscoveryFingerprintRecorder(new FingerprintStore()),
            new AuditLogger(NullLogger<AuditLogger>.Instance));
    }

    private sealed class FakeHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new FakeHandler());
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(SwaggerJson, Encoding.UTF8, "application/json")
            });
    }
}
