using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class AuthorizationServiceTests
{
    private static AuthorizationService CreateSut()
    {
        var options = Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot, ControllersPath = "Api" });
        var workspace = new SolutionWorkspace(options);
        var scanner = new ControllerScanner(options);
        return new AuthorizationService(workspace, scanner);
    }

    // ---- Positive ----

    [Fact]
    public async Task GetAuthorization_FindsAuthorizedEndpoint()
    {
        var sut = CreateSut();

        var result = await sut.GetAuthorizationAsync(null, CancellationToken.None);

        Assert.NotEmpty(result.Endpoints);
        Assert.Contains(result.Endpoints, e => e.Authorize && e.Route.Contains("api/orders"));
    }

    [Fact]
    public async Task GetAuthorization_FindsAllowAnonymous()
    {
        var sut = CreateSut();

        var result = await sut.GetAuthorizationAsync(null, CancellationToken.None);

        Assert.Contains(result.Endpoints, e => e.AllowAnonymous);
    }

    [Fact]
    public async Task GetAuthorization_FiltersByRoute()
    {
        var sut = CreateSut();

        var result = await sut.GetAuthorizationAsync("api/orders", CancellationToken.None);

        Assert.NotEmpty(result.Endpoints);
        Assert.All(result.Endpoints, e => Assert.Contains("api/orders", e.Route));
    }

    // ---- Negative ----

    [Fact]
    public async Task GetAuthorization_NoMatch_ReturnsEmpty()
    {
        var sut = CreateSut();

        var result = await sut.GetAuthorizationAsync("does-not-exist", CancellationToken.None);

        Assert.Empty(result.Endpoints);
    }
}