namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class SourceCodeReaderServiceTests
{
    // ---- Positive ----

    [Fact]
    public async Task GetFileContent_ReturnsRequestedLineRange()
    {
        var sut = TestHarness.CreateReaderService();

        var content = await sut.GetFileContentAsync("OrderService.cs", 1, 5, CancellationToken.None);

        Assert.NotNull(content);
        Assert.Equal(1, content.StartLine);
        Assert.Equal(5, content.EndLine);
        Assert.Equal(5, content.Lines.Count);
    }

    [Fact]
    public async Task SearchCodeText_FindsLiteralText()
    {
        var sut = TestHarness.CreateReaderService();

        var hits = await sut.SearchCodeTextAsync("Insufficient stock", null, null, 100, CancellationToken.None);

        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.EndsWith("OrderService.cs", h.File, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SearchCodeText_FindsTextInComments()
    {
        var sut = TestHarness.CreateReaderService();

        var hits = await sut.SearchCodeTextAsync("Overload of FindAsync", null, null, 100, CancellationToken.None);

        Assert.NotEmpty(hits);
    }

    [Fact]
    public async Task GetSourceCode_BySymbolKey_ReturnsDeclaration()
    {
        var sut = TestHarness.CreateReaderService();
        var symbolKey = await ResolveKeyAsync("CreateAsync", "OrderService");

        var content = await sut.GetSourceCodeAsync(symbolKey, CancellationToken.None);

        Assert.NotNull(content);
        Assert.NotEmpty(content.Lines);
    }

    // ---- Negative ----

    [Fact]
    public async Task GetFileContent_OutsideSolution_ReturnsNull()
    {
        var sut = TestHarness.CreateReaderService();

        var content = await sut.GetFileContentAsync("C:/outside/NotReal.cs", 1, 5, CancellationToken.None);

        Assert.Null(content);
    }

    [Fact]
    public async Task GetFileContent_NonexistentFile_ReturnsNull()
    {
        var sut = TestHarness.CreateReaderService();

        var content = await sut.GetFileContentAsync("DoesNotExist.cs", 1, 5, CancellationToken.None);

        Assert.Null(content);
    }

    [Fact]
    public async Task SearchCodeText_EmptyText_ReturnsEmpty()
    {
        var sut = TestHarness.CreateReaderService();

        var hits = await sut.SearchCodeTextAsync("", null, null, 100, CancellationToken.None);

        Assert.Empty(hits);
    }

    [Fact]
    public async Task SearchCodeText_NoMatch_ReturnsEmpty()
    {
        var sut = TestHarness.CreateReaderService();

        var hits = await sut.SearchCodeTextAsync("zzz-no-such-text-zzz", null, null, 100, CancellationToken.None);

        Assert.Empty(hits);
    }

    [Fact]
    public async Task GetSourceCode_UnknownSymbol_ReturnsNull()
    {
        var sut = TestHarness.CreateReaderService();

        var content = await sut.GetSourceCodeAsync("M:Does.Not.Exist", CancellationToken.None);

        Assert.Null(content);
    }

    // ---- Edge ----

    [Fact]
    public async Task GetFileContent_EndLineBeyondFile_ClampsToFileEnd()
    {
        var sut = TestHarness.CreateReaderService();

        var content = await sut.GetFileContentAsync("Order.cs", 1, 99999, CancellationToken.None);

        Assert.NotNull(content);
        Assert.Equal(1, content.StartLine);
        Assert.True(content.EndLine <= content.Lines.Count);
    }

    [Fact]
    public async Task GetFileContent_ZeroOrNegativeLines_DefaultsToFirstLine()
    {
        var sut = TestHarness.CreateReaderService();

        var content = await sut.GetFileContentAsync("Order.cs", 0, 0, CancellationToken.None);

        Assert.NotNull(content);
        Assert.Equal(1, content.StartLine);
    }

    [Fact]
    public async Task SearchCodeText_RespectsLimit()
    {
        var sut = TestHarness.CreateReaderService();

        var hits = await sut.SearchCodeTextAsync("Order", null, null, 2, CancellationToken.None);

        Assert.True(hits.Count <= 2);
    }

    [Fact]
    public async Task SearchCodeText_FiltersByFile()
    {
        var sut = TestHarness.CreateReaderService();

        var hits = await sut.SearchCodeTextAsync("Order", null, "OrderService.cs", 100, CancellationToken.None);

        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.EndsWith("OrderService.cs", h.File, StringComparison.OrdinalIgnoreCase));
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
            var symbol = compilation.GetSymbolsWithName(n => n == methodName, Microsoft.CodeAnalysis.SymbolFilter.Member)
                .FirstOrDefault(s => s.ContainingType?.Name == typeName);
            if (symbol is not null)
                return symbol.GetDocumentationCommentId()!;
        }
        Assert.Fail($"symbol {typeName}.{methodName} not found");
        return string.Empty;
    }
}