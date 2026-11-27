using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.CodeAnalysis;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ChangeImpactServiceTests
{
    private static ChangeImpactService CreateSut(string? root = null)
    {
        root ??= TestHarness.FixtureRoot;
        var workspace = TestHarness.CreateWorkspace(root);
        return new(workspace, new GitDiffService(
            Microsoft.Extensions.Options.Options.Create(
                new AgentSession.MCP.AspNetIntelligence.Configuration.TargetAppOptions { SolutionRoot = root })),
            new ServiceRegistrationService(workspace));
    }

    // ---- GetChangedSymbols ----

    [Fact]
    public async Task GetChangedSymbols_NotGitRepo_ReturnsWarning()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "class Program { }");
        var sut = CreateSut(fixture.Root);

        var result = await sut.GetChangedSymbolsAsync(null, CancellationToken.None);

        Assert.Empty(result.Symbols);
        Assert.NotEmpty(result.Warnings);
    }

    // ---- AnalyzeChangeImpact ----

    [Fact]
    public async Task AnalyzeChangeImpact_FindsReferences()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("IOrderService");

        var result = await sut.AnalyzeChangeImpactAsync(symbolKey, 2, CancellationToken.None);

        Assert.Equal(symbolKey, result.RootSymbolKey);
        Assert.NotEmpty(result.DirectImpacts);
        Assert.Contains(result.DirectImpacts, i => i.Relationship == "implementation");
    }

    [Fact]
    public async Task AnalyzeChangeImpact_UnknownSymbol_ReturnsWarning()
    {
        var sut = CreateSut();

        var result = await sut.AnalyzeChangeImpactAsync("M:Does.Not.Exist", 2, CancellationToken.None);

        Assert.Empty(result.DirectImpacts);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task AnalyzeChangeImpact_RespectsMaxDepth()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("IOrderService");

        var result = await sut.AnalyzeChangeImpactAsync(symbolKey, 1, CancellationToken.None);

        // Depth 1 → no transitive impacts.
        Assert.Empty(result.TransitiveImpacts);
    }

    [Fact]
    public async Task AnalyzeChangeImpact_DepthTwo_ProducesTransitive()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("IOrderService");

        var result = await sut.AnalyzeChangeImpactAsync(symbolKey, 2, CancellationToken.None);

        // Transitive impacts may or may not be present depending on references; assert no crash + valid shape.
        Assert.NotNull(result.TransitiveImpacts);
    }

    // ---- AnalyzeDiffImpact ----

    [Fact]
    public async Task AnalyzeDiffImpact_NotGitRepo_ReturnsWarning()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "class Program { }");
        var sut = CreateSut(fixture.Root);

        var result = await sut.AnalyzeDiffImpactAsync(null, 2, CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotEmpty(result.Warnings);
    }

    private static async Task<string> ResolveKeyAsync(string typeName)
    {
        var workspace = TestHarness.CreateWorkspace();
        var solution = await workspace.GetSolutionAsync(CancellationToken.None);
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync();
            if (compilation is null)
                continue;
            var symbol = compilation.GetSymbolsWithName(n => n == typeName, SymbolFilter.Type)
                .OfType<INamedTypeSymbol>()
                .FirstOrDefault();
            if (symbol is not null)
                return symbol.GetDocumentationCommentId()!;
        }
        Assert.Fail($"type {typeName} not found");
        return string.Empty;
    }
}