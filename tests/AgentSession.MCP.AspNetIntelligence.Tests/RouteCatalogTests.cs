using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class RouteCatalogTests
{
    private readonly RouteCatalog _sut = new();

    private static ApiOperationDto Api(string method, string route, string? controller = null, string[]? tags = null) =>
        new("Loan", $"{method}_{route}", method, route, controller, null, tags ?? [], [], null, [], [], false, false);

    [Fact]
    public void Search_ByQuery_FiltersOperationIdAndRoute()
    {
        ApiOperationDto[] operations = [Api("GET", "/api/loan"), Api("GET", "/api/creditline")];

        var result = _sut.Search(operations, "creditline", null, null, null, 25, 1);

        Assert.Single(result);
        Assert.Equal("/api/creditline", result[0].Route);
    }

    [Fact]
    public void Search_ByMethodAndTag_Filters()
    {
        ApiOperationDto[] operations = [Api("GET", "/api/loan", tags: ["loan"]), Api("POST", "/api/loan", tags: ["loan"])];

        var result = _sut.Search(operations, null, ["GET"], null, "loan", 25, 1);

        Assert.Single(result);
        Assert.Equal("GET", result[0].Method);
    }

    [Fact]
    public void Diff_ReturnsUndocumentedAndStale()
    {
        ApiOperationDto[] openApi = [Api("GET", "/api/loan"), Api("GET", "/api/stale")];
        RouteEntry[] runtime =
        [
            new RouteEntry("LoanController", "GET", "/api/loan", false, false, null),
            new RouteEntry("LoanController", "POST", "/api/loan", false, false, null)
        ];

        var result = _sut.Diff(openApi, runtime);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, d => d.Kind == "undocumented_endpoint" && d.Object == "POST /api/loan");
        Assert.Contains(result, d => d.Kind == "stale_documented_endpoint" && d.Object == "GET /api/stale");
    }

    [Fact]
    public void Diff_NormalizesLeadingSlash_NoFalseDrift()
    {
        ApiOperationDto[] openApi = [Api("GET", "/api/usecase/GetCustomerTabsUseCase/GetCustomerTabs")];
        RouteEntry[] runtime =
        [
            new RouteEntry("GetCustomerTabsUseCaseController", "GET", "api/usecase/GetCustomerTabsUseCase/GetCustomerTabs", false, false, null)
        ];

        var result = _sut.Diff(openApi, runtime);

        Assert.Empty(result);
    }

    [Fact]
    public void Diff_EmitsNormalizedForm()
    {
        ApiOperationDto[] openApi = [];
        RouteEntry[] runtime = [new RouteEntry("LoanController", "GET", "api/loan", false, false, null)];

        var result = _sut.Diff(openApi, runtime);

        var difference = Assert.Single(result);
        Assert.Equal("GET /api/loan", difference.Object);
    }

    [Fact]
    public void ApplyRuntimeMatch_SetsTrueForMatchingRouteDespiteLeadingSlash()
    {
        ApiOperationDto[] openApi = [Api("GET", "/api/usecase/GetCustomerTabsUseCase/GetCustomerTabs")];
        RouteEntry[] runtime =
        [
            new RouteEntry("GetCustomerTabsUseCaseController", "GET", "api/usecase/GetCustomerTabsUseCase/GetCustomerTabs", false, false, null)
        ];

        var result = _sut.ApplyRuntimeMatch(openApi, runtime);

        Assert.True(result[0].RuntimeMatched);
    }

    [Fact]
    public void Diff_AssignsInfoToRestrictedCrudAndReviewToHandWrittenRoutes()
    {
        ApiOperationDto[] openApi = [];
        RouteEntry[] runtime =
        [
            new RouteEntry("AssignmentModuleController", "GET", "/restricted/AssignmentModule/AssignmentRestricted", false, false, null),
            new RouteEntry("CacheController", "DELETE", "/Internals/Cache/Clear", false, false, null)
        ];

        var result = _sut.Diff(openApi, runtime);

        Assert.Contains(result, d => d.Object.Contains("/restricted/") && d.Severity == "info");
        Assert.Contains(result, d => d.Object.Contains("/Internals/") && d.Severity == "review");
    }

    [Fact]
    public void ApplyRuntimeMatch_SetsFalseWhenRouteAbsent()
    {
        ApiOperationDto[] openApi = [Api("GET", "/api/usecase/GetCustomerTabsUseCase/GetCustomerTabs")];
        RouteEntry[] runtime = [new RouteEntry("OtherController", "GET", "api/other", false, false, null)];

        var result = _sut.ApplyRuntimeMatch(openApi, runtime);

        Assert.False(result[0].RuntimeMatched);
    }
}