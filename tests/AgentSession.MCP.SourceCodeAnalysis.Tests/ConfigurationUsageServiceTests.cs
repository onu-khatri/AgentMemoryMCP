using AgentSession.MCP.SourceCodeAnalysis.Roslyn;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ConfigurationUsageServiceTests
{
    private static ConfigurationUsageService CreateSut() =>
        new(TestHarness.CreateWorkspace());

    // ---- Positive ----

    [Fact]
    public async Task FindUsage_FindsGetSection()
    {
        var sut = CreateSut();

        var result = await sut.FindUsageAsync(null, CancellationToken.None);

        Assert.Contains(result.Usages, u => u.Key == "Payments:Timeout" && u.Kind == "GetSection");
    }

    [Fact]
    public async Task FindUsage_FindsGetConnectionString()
    {
        var sut = CreateSut();

        var result = await sut.FindUsageAsync(null, CancellationToken.None);

        Assert.Contains(result.Usages, u => u.Key == "Default" && u.Kind == "GetConnectionString");
    }

    [Fact]
    public async Task FindUsage_FiltersByKey()
    {
        var sut = CreateSut();

        var result = await sut.FindUsageAsync("Payments", CancellationToken.None);

        Assert.NotEmpty(result.Usages);
        Assert.All(result.Usages, u => Assert.Contains("Payments", u.Key));
    }

    // ---- Negative ----

    [Fact]
    public async Task FindUsage_NoMatch_ReturnsEmpty()
    {
        var sut = CreateSut();

        var result = await sut.FindUsageAsync("DoesNotExist", CancellationToken.None);

        Assert.Empty(result.Usages);
    }

    // ---- Edge ----

    [Fact]
    public async Task FindUsage_EmptySolution_ReturnsWarning()
    {
        var sut = new ConfigurationUsageService(TestHarness.CreateWorkspace("C:/nonexistent/path"));

        var result = await sut.FindUsageAsync(null, CancellationToken.None);

        Assert.Empty(result.Usages);
        Assert.NotEmpty(result.Warnings);
    }
}