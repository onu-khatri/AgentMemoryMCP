using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class SolutionOverviewServiceTests
{
    // ---- Positive ----

    [Fact]
    public async Task GetOverview_ReturnsAllProjects()
    {
        var sut = TestHarness.CreateOverviewService();

        var overview = await sut.GetOverviewAsync(null, CancellationToken.None);

        Assert.NotNull(overview);
        Assert.Equal(4, overview.Projects.Count);
        Assert.Contains(overview.Projects, p => p.Name == "Domain");
        Assert.Contains(overview.Projects, p => p.Name == "Application");
        Assert.Contains(overview.Projects, p => p.Name == "Api");
        Assert.Contains(overview.Projects, p => p.Name == "Tests");
    }

    [Fact]
    public async Task GetOverview_ReportsDependencyDirection()
    {
        var sut = TestHarness.CreateOverviewService();

        var overview = await sut.GetOverviewAsync(null, CancellationToken.None);

        var application = overview.Projects.Single(p => p.Name == "Application");
        Assert.Contains("Domain", application.ProjectReferences);
        var api = overview.Projects.Single(p => p.Name == "Api");
        Assert.Contains("Application", api.ProjectReferences);
    }

    [Fact]
    public async Task GetOverview_ReportsAssemblyNameAndOutputType()
    {
        var sut = TestHarness.CreateOverviewService();

        var overview = await sut.GetOverviewAsync(null, CancellationToken.None);

        var domain = overview.Projects.Single(p => p.Name == "Domain");
        Assert.Equal("Domain", domain.AssemblyName);
        Assert.Equal("Library", domain.OutputType);
    }

    [Fact]
    public async Task GetOverview_FiltersByProjectName()
    {
        var sut = TestHarness.CreateOverviewService();

        var overview = await sut.GetOverviewAsync("Domain", CancellationToken.None);

        Assert.Single(overview.Projects);
        Assert.Equal("Domain", overview.Projects[0].Name);
    }

    [Fact]
    public async Task GetOverview_FilterIsCaseInsensitive()
    {
        var sut = TestHarness.CreateOverviewService();

        var overview = await sut.GetOverviewAsync("domain", CancellationToken.None);

        Assert.Single(overview.Projects);
        Assert.Equal("Domain", overview.Projects[0].Name);
    }

    // ---- Negative ----

    [Fact]
    public async Task GetOverview_NoMatch_ReturnsWarning()
    {
        var sut = TestHarness.CreateOverviewService();

        var overview = await sut.GetOverviewAsync("DoesNotExist", CancellationToken.None);

        Assert.Empty(overview.Projects);
        Assert.Contains(overview.Warnings, w => w.Contains("no projects matched"));
    }

    // ---- Edge ----

    [Fact]
    public async Task GetOverview_EmptySolutionRoot_ReturnsNoProjects()
    {
        var sut = new SolutionOverviewService(
            Options.Create(new TargetAppOptions { SolutionRoot = "C:/nonexistent/path" }),
            new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = "C:/nonexistent/path" })));

        var overview = await sut.GetOverviewAsync(null, CancellationToken.None);

        Assert.Empty(overview.Projects);
    }

    [Fact]
    public async Task GetOverview_Cancellation_Throws()
    {
        var sut = TestHarness.CreateOverviewService();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.GetOverviewAsync(null, cts.Token));
    }
}