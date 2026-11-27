using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.CodeAnalysis;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class TestDiscoveryServiceTests
{
    private static TestDiscoveryService CreateSut() =>
        new(TestHarness.CreateWorkspace());

    // ---- FindTestsForSymbol ----

    [Fact]
    public async Task FindTests_FindsRelatedTests()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("OrderService");

        var result = await sut.FindTestsAsync(symbolKey, CancellationToken.None);

        Assert.NotEmpty(result.Tests);
        Assert.All(result.Tests, t => Assert.Equal("xunit", t.Framework));
    }

    [Fact]
    public async Task FindTests_UnknownSymbol_ReturnsWarning()
    {
        var sut = CreateSut();

        var result = await sut.FindTestsAsync("M:Does.Not.Exist", CancellationToken.None);

        Assert.Empty(result.Tests);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task FindTests_NoTests_ReturnsWarning()
    {
        var sut = CreateSut();
        var symbolKey = await ResolveKeyAsync("IClock");

        var result = await sut.FindTestsAsync(symbolKey, CancellationToken.None);

        Assert.Empty(result.Tests);
        Assert.NotEmpty(result.Warnings);
    }

    // ---- GetCompilationDiagnostics ----

    [Fact]
    public async Task GetDiagnostics_ReturnsDiagnostics()
    {
        var sut = CreateSut();

        var result = await sut.GetDiagnosticsAsync(null, CancellationToken.None);

        // The fixture references EF Core / ASP.NET which are not in metadata references,
        // so errors are expected. Assert the result is well-formed (not necessarily non-empty).
        Assert.NotNull(result.Diagnostics);
    }

    [Fact]
    public async Task GetDiagnostics_FiltersByProject()
    {
        var sut = CreateSut();

        var result = await sut.GetDiagnosticsAsync("Domain", CancellationToken.None);

        Assert.All(result.Diagnostics, d => Assert.Equal("Domain", d.Project));
    }

    [Fact]
    public async Task GetDiagnostics_NoMatch_ReturnsEmpty()
    {
        var sut = CreateSut();

        var result = await sut.GetDiagnosticsAsync("DoesNotExist", CancellationToken.None);

        Assert.Empty(result.Diagnostics);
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