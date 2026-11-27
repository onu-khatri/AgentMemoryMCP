using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class EndpointTraceServiceTests
{
    private static EndpointTraceService CreateSut(string? ignorePaths = null)
    {
        var root = TestHarness.FixtureRoot;
        var options = Options.Create(new TargetAppOptions { SolutionRoot = root, ControllersPath = "Api" });
        var workspace = new SolutionWorkspace(options);
        var scanner = new ControllerScanner(options);
        var serviceRegistration = new ServiceRegistrationService(workspace);
        var dbContext = new DbContextModelService(workspace);
        var traceOptions = Options.Create(new EndpointTraceOptions { IgnorePaths = ignorePaths ?? string.Empty });
        return new EndpointTraceService(workspace, scanner, serviceRegistration, dbContext, traceOptions);
    }

    // ---- Positive ----

    [Fact]
    public async Task Trace_ControllerEndpoint_ProducesFlowGraph()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("POST", "/api/orders", CancellationToken.None);

        Assert.Equal("POST", result.HttpMethod);
        Assert.Equal("/api/orders", result.Route);
        Assert.NotEmpty(result.Nodes);
        Assert.Contains(result.Nodes, n => n.Kind == "endpoint");
    }

    [Fact]
    public async Task Trace_ControllerEndpoint_IncludesHandler()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("POST", "/api/orders", CancellationToken.None);

        Assert.Contains(result.Nodes, n => n.Kind == "handler");
    }

    [Fact]
    public async Task Trace_MinimalApiEndpoint_ProducesFlowGraph()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("GET", "/api/products/{id}", CancellationToken.None);

        Assert.NotEmpty(result.Nodes);
        Assert.Contains(result.Nodes, n => n.Kind == "endpoint");
    }

    // ---- Negative ----

    [Fact]
    public async Task Trace_UnknownEndpoint_ReturnsWarning()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("GET", "/api/does-not-exist", CancellationToken.None);

        Assert.Empty(result.Nodes);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task Trace_WrongMethod_ReturnsWarning()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("DELETE", "/api/orders", CancellationToken.None);

        Assert.Empty(result.Nodes);
        Assert.NotEmpty(result.Warnings);
    }

    // ---- Edge ----

    [Fact]
    public async Task Trace_RouteWithLeadingSlash_Matches()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("POST", "/api/orders", CancellationToken.None);

        Assert.NotEmpty(result.Nodes);
    }

    [Fact]
    public async Task Trace_RouteWithoutLeadingSlash_Matches()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("POST", "api/orders", CancellationToken.None);

        Assert.NotEmpty(result.Nodes);
    }

    [Fact]
    public async Task Trace_ControllerEndpoint_ScopesDatabaseOperationsToSlice()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("POST", "/api/orders", CancellationToken.None);

        Assert.DoesNotContain(result.Edges, e => e.Relationship == "may-reach");
        Assert.Contains(result.Nodes, n => n.Kind == "db-operation");
        Assert.All(
            result.Edges.Where(e => e.Relationship == "persists"),
            e => Assert.Equal(EvidenceKind.ConfirmedStatic, e.Kind));
    }

    [Fact]
    public async Task Trace_IgnorePathsGlob_ExcludesDatabaseOperations()
    {
        var sut = CreateSut("*");

        var result = await sut.TraceAsync("POST", "/api/orders", CancellationToken.None);

        Assert.DoesNotContain(result.Nodes, n => n.Kind == "db-operation");
    }
}