using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class EndpointPatternMatcherTests
{
    private readonly EndpointPatternMatcher _sut = new();

    private static ApiOperationDto Api(string method, string route) =>
        new("Loan", $"{method}_{route}", method, route, null, null, [], [], null, [], [], false, false);

    [Fact]
    public void Resolve_MethodWildcard_ReturnsMatchingMethodsAndDeduplicates()
    {
        ApiOperationDto[] endpoints = [Api("GET", "/api/loan"), Api("GET", "/api/creditline"), Api("POST", "/api/loan")];

        var result = _sut.Resolve("GET /api/*", endpoints);

        Assert.Equal(2, result.Count);
        Assert.All(result, r => Assert.Equal("GET", r.Method));
    }

    [Fact]
    public void Resolve_SegmentWildcard_MatchesAnySegments()
    {
        ApiOperationDto[] endpoints = [Api("GET", "/api/loans/1/details"), Api("GET", "/other")];

        var result = _sut.Resolve("/api/*/details", endpoints);

        Assert.Single(result);
        Assert.Equal("/api/loans/1/details", result[0].Route);
    }

    [Fact]
    public void Resolve_NoMatch_ReturnsEmpty()
    {
        ApiOperationDto[] endpoints = [Api("GET", "/api/loan")];

        var result = _sut.Resolve("DELETE /api/loan", endpoints);

        Assert.Empty(result);
    }
}