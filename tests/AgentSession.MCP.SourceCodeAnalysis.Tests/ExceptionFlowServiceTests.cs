using AgentSession.MCP.SourceCodeAnalysis.Roslyn;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ExceptionFlowServiceTests
{
    private static ExceptionFlowService CreateSut() =>
        new(TestHarness.CreateWorkspace());

    // ---- Positive ----

    [Fact]
    public async Task Trace_FindsThrowSites()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync(null, CancellationToken.None);

        Assert.NotEmpty(result.ThrowSites);
        Assert.Contains(result.ThrowSites, t => t.ExceptionType.Contains("InvalidOperationException"));
    }

    [Fact]
    public async Task Trace_FindsCatchSites()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync(null, CancellationToken.None);

        Assert.NotEmpty(result.CatchSites);
        Assert.Contains(result.CatchSites, c => c.ExceptionType.Contains("InvalidOperationException"));
    }

    [Fact]
    public async Task Trace_FindsExceptionHandlers()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync(null, CancellationToken.None);

        Assert.Contains(result.Handlers, h => h.Kind == "handler");
    }

    [Fact]
    public async Task Trace_FiltersByExceptionType()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("InvalidOperationException", CancellationToken.None);

        Assert.NotEmpty(result.ThrowSites);
        Assert.All(result.ThrowSites, t => Assert.Contains("InvalidOperationException", t.ExceptionType));
    }

    // ---- Negative ----

    [Fact]
    public async Task Trace_NoMatch_ReturnsEmpty()
    {
        var sut = CreateSut();

        var result = await sut.TraceAsync("DoesNotExistException", CancellationToken.None);

        Assert.Empty(result.ThrowSites);
        Assert.Empty(result.CatchSites);
    }

    // ---- Edge ----

    [Fact]
    public async Task Trace_EmptySolution_ReturnsWarning()
    {
        var sut = new ExceptionFlowService(TestHarness.CreateWorkspace("C:/nonexistent/path"));

        var result = await sut.TraceAsync(null, CancellationToken.None);

        Assert.Empty(result.ThrowSites);
        Assert.NotEmpty(result.Warnings);
    }
}