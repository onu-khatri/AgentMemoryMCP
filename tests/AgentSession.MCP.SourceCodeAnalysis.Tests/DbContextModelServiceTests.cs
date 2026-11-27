using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class DbContextModelServiceTests
{
    // ---- Positive ----

    [Fact]
    public async Task GetModel_DiscoversDbContextAndEntities()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.GetModelAsync(null, CancellationToken.None);

        Assert.NotEmpty(result.Contexts);
        var context = result.Contexts.First(c => c.Name == "AppDbContext");
        Assert.Contains(context.Entities, e => e.EntityType.Contains("Order"));
    }

    [Fact]
    public async Task GetModel_FiltersByContextName()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.GetModelAsync("AppDbContext", CancellationToken.None);

        Assert.Single(result.Contexts);
        Assert.Equal("AppDbContext", result.Contexts[0].Name);
    }

    [Fact]
    public async Task FindOperations_DiscoversInsertAndCommit()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.FindOperationsAsync(null, CancellationToken.None);

        Assert.Contains(result.Operations, o => o.Operation == "insert" && o.EntityType.Contains("Order"));
        Assert.Contains(result.Operations, o => o.Operation == "commit" && o.CommitsWrite);
    }

    [Fact]
    public async Task FindOperations_DiscoversExecuteUpdateAndDelete()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.FindOperationsAsync(null, CancellationToken.None);

        Assert.Contains(result.Operations, o => o.Operation == "update" && o.CommitsWrite);
        Assert.Contains(result.Operations, o => o.Operation == "delete" && o.CommitsWrite);
    }

    [Fact]
    public async Task FindOperations_LinksOperationToMethod()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.FindOperationsAsync(null, CancellationToken.None);

        var insert = result.Operations.First(o => o.Operation == "insert");
        Assert.Equal("Add", insert.MethodName);
    }

    // ---- Negative ----

    [Fact]
    public async Task GetModel_NoMatch_ReturnsEmpty()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.GetModelAsync("DoesNotExist", CancellationToken.None);

        Assert.Empty(result.Contexts);
    }

    [Fact]
    public async Task FindOperations_NoMatch_ReturnsEmpty()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.FindOperationsAsync("DoesNotExist", CancellationToken.None);

        Assert.Empty(result.Operations);
    }

    // ---- Edge ----

    [Fact]
    public async Task GetModel_EmptySolution_ReturnsWarning()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace("C:/nonexistent/path"));

        var result = await sut.GetModelAsync(null, CancellationToken.None);

        Assert.Empty(result.Contexts);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task FindOperations_FiltersByEntity()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.FindOperationsAsync("Order", CancellationToken.None);

        Assert.NotEmpty(result.Operations);
        Assert.All(result.Operations, o => Assert.Contains("Order", o.EntityType));
    }

    [Fact]
    public async Task FindOperations_Cancellation_Throws()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sut.FindOperationsAsync(null, cts.Token));
    }
}