using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using Microsoft.CodeAnalysis;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class CallGraphServiceTests
{
    // ---- Positive ----

    [Fact]
    public async Task GetCallGraph_TracesCallees()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var graph = await sut.GetCallGraphAsync(symbolKey, 3, 200, CancellationToken.None);

        Assert.NotNull(graph);
        Assert.Equal(symbolKey, graph.RootSymbolKey);
        Assert.NotEmpty(graph.Edges);
        Assert.Contains(graph.Edges, e => e.ToDisplayName.Contains("ValidatePaymentAsync"));
    }

    [Fact]
    public async Task GetCallGraph_MarksInterfaceCallAsInferred()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var graph = await sut.GetCallGraphAsync(symbolKey, 3, 200, CancellationToken.None);

        var edge = graph.Edges.First(e => e.ToDisplayName.Contains("ValidatePaymentAsync"));
        Assert.Equal(EvidenceKind.Inferred, edge.Kind);
    }

    [Fact]
    public async Task GetCallGraph_IncludesNodesForCallees()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var graph = await sut.GetCallGraphAsync(symbolKey, 3, 200, CancellationToken.None);

        Assert.True(graph.Nodes.Count >= 2);
    }

    // ---- Negative ----

    [Fact]
    public async Task GetCallGraph_UnknownSymbol_ReturnsWarning()
    {
        var sut = TestHarness.CreateCallGraphService();

        var graph = await sut.GetCallGraphAsync("M:Does.Not.Exist", 3, 200, CancellationToken.None);

        Assert.Empty(graph.Edges);
        Assert.Contains(graph.Warnings, w => w.Contains("not resolvable"));
    }

    // ---- Edge ----

    [Fact]
    public async Task GetCallGraph_RespectsMaxDepth()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var graph = await sut.GetCallGraphAsync(symbolKey, 1, 200, CancellationToken.None);

        Assert.Equal(1, graph.MaxDepth);
        Assert.All(graph.Edges, e => Assert.Equal(symbolKey, e.FromSymbolKey));
    }

    [Fact]
    public async Task GetCallGraph_RespectsLimit()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var graph = await sut.GetCallGraphAsync(symbolKey, 5, 1, CancellationToken.None);

        Assert.True(graph.Edges.Count <= 1);
        Assert.True(graph.Truncated);
    }

    [Fact]
    public async Task GetCallGraph_ZeroMaxDepth_DefaultsToThree()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var graph = await sut.GetCallGraphAsync(symbolKey, 0, 200, CancellationToken.None);

        Assert.Equal(3, graph.MaxDepth);
    }

    [Fact]
    public async Task GetCallGraph_Cancellation_Throws()
    {
        var sut = TestHarness.CreateCallGraphService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.GetCallGraphAsync(symbolKey, 3, 200, cts.Token));
    }

    private static async Task<string> ResolveKeyAsync(string methodName, string typeName)
    {
        var workspace = TestHarness.CreateWorkspace();
        var solution = await workspace.GetSolutionAsync(CancellationToken.None);
        foreach (var project in solution.Projects)
        {
            var compilation = await project.GetCompilationAsync();
            if (compilation is null)
                continue;
            var symbol = compilation.GetSymbolsWithName(n => n == methodName, SymbolFilter.Member)
                .FirstOrDefault(s => s.ContainingType?.Name == typeName);
            if (symbol is not null)
                return symbol.GetDocumentationCommentId()!;
        }
        Assert.Fail($"symbol {typeName}.{methodName} not found");
        return string.Empty;
    }
}