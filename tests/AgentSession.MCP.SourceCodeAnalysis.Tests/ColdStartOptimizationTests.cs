using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ColdStartOptimizationTests
{
    // ---- Tier 0 text search ----

    [Fact]
    public async Task SearchCodeText_FiltersByProject_WithoutBuildingSolution()
    {
        var sut = TestHarness.CreateReaderService();

        // A string contained in multiple fixtures; filtering by project narrows the result set.
        var allHits = await sut.SearchCodeTextAsync("Order", null, null, 1000, CancellationToken.None);
        var applicationHits = await sut.SearchCodeTextAsync("OrderService", "Application", null, 1000, CancellationToken.None);

        Assert.NotEmpty(allHits);
        Assert.NotEmpty(applicationHits);
        Assert.All(applicationHits, h => Assert.Contains("Application", h.File, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Source-file enumeration excludes .tmp ----

    [Fact]
    public async Task EnumerateSourceFiles_ExcludesTmpDirectory()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "class Program { }");
        fixture.AddSource("app", ".tmp/sca/ignored.cs", "class Ignored { }"); // under .tmp, must be excluded

        var workspace = new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));

        var files = workspace.EnumerateSourceFiles().ToList();

        Assert.Single(files);
        Assert.DoesNotContain(files, f => f.Replace('\\', '/').Contains("/.tmp/", StringComparison.OrdinalIgnoreCase));

        _ = await workspace.GetSolutionAsync(CancellationToken.None);
    }

    [Fact]
    public void GetProjectNameForFile_ResolvesOwningProject()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("domain");
        fixture.AddProject("application");
        fixture.AddSource("domain", "Order.cs", "namespace Domain; public class Order { }");
        fixture.AddSource("application", "OrderService.cs", "namespace Application; public class OrderService { }");

        var workspace = new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));

        Assert.Equal("domain", workspace.GetProjectNameForFile(Path.Combine(fixture.Root, "domain", "Order.cs")));
        Assert.Equal("application", workspace.GetProjectNameForFile(Path.Combine(fixture.Root, "application", "OrderService.cs")));
    }

    // ---- Rehydratable index round-trip ----

    [Fact]
    public async Task Index_RoundTrip_RehydratesOnColdRestart()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "class Program { static void Main() { } }");
        fixture.AddSource("app", "Service.cs", "class Service { }");

        var first = new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));
        var solution1 = await first.GetSolutionAsync(CancellationToken.None);
        Assert.Single(solution1.Projects);

        var indexPath = Path.Combine(fixture.Root, ".tmp", "sca", "index.json");
        Assert.True(File.Exists(indexPath), "The rehydratable index was not persisted under .tmp/sca.");

        var second = new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));
        var solution2 = await second.GetSolutionAsync(CancellationToken.None);

        Assert.Equal(solution1.Projects.Count(), solution2.Projects.Count());
    }

    // ---- Single-flight caching is preserved under the lazy refactor ----

    [Fact]
    public async Task GetSolution_CachesUntilSourceChanges_WithLazyLoaders()
    {
        var workspace = TestHarness.CreateWorkspace();

        var solution1 = await workspace.GetSolutionAsync(CancellationToken.None);
        var solution2 = await workspace.GetSolutionAsync(CancellationToken.None);

        Assert.Same(solution1, solution2);
    }
}

/// <summary>Builds a disposable solution-root fixture under the OS temp directory.</summary>
internal sealed class TempSolutionFixture : IDisposable
{
    public string Root { get; }

    public TempSolutionFixture()
    {
        Root = Path.Combine(Path.GetTempPath(), "sca-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public void AddProject(string name)
    {
        var dir = Path.Combine(Root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{name}.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
    }

    public void AddSource(string project, string relativePath, string content)
    {
        var path = Path.Combine(Root, project, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch { /* best-effort cleanup */ }
    }
}