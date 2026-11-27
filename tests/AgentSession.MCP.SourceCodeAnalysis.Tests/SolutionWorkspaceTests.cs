namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class SolutionWorkspaceTests
{
    // ---- Positive ----

    [Fact]
    public async Task GetSolution_DetectsMultipleProjects()
    {
        var workspace = TestHarness.CreateWorkspace();

        var solution = await workspace.GetSolutionAsync(CancellationToken.None);

        Assert.Equal(4, solution.Projects.Count());
    }

    [Fact]
    public async Task GetSolution_AssignsDocumentsToOwningProject()
    {
        var workspace = TestHarness.CreateWorkspace();

        var solution = await workspace.GetSolutionAsync(CancellationToken.None);

        var api = solution.Projects.Single(p => p.Name == "Api");
        Assert.Contains(api.Documents, d => d.FilePath!.EndsWith("OrdersController.cs"));
        var application = solution.Projects.Single(p => p.Name == "Application");
        Assert.Contains(application.Documents, d => d.FilePath!.EndsWith("OrderService.cs"));
    }

    [Fact]
    public void GetSnapshotId_IsStableForUnchangedSource()
    {
        var workspace = TestHarness.CreateWorkspace();

        var id1 = workspace.GetSnapshotId();
        var id2 = workspace.GetSnapshotId();

        Assert.Equal(id1, id2);
    }

    [Fact]
    public void GetSnapshotId_HasExpectedPrefix()
    {
        var workspace = TestHarness.CreateWorkspace();

        var id = workspace.GetSnapshotId();

        Assert.StartsWith("sha256:", id);
    }

    // ---- Edge ----

    [Fact]
    public async Task GetSolution_EmptyRoot_FallsBackToSingleProject()
    {
        var workspace = TestHarness.CreateWorkspace("C:/nonexistent/path");

        var solution = await workspace.GetSolutionAsync(CancellationToken.None);

        Assert.Single(solution.Projects);
        Assert.Equal("Consumer", solution.Projects.First().Name);
    }

    [Fact]
    public async Task GetSolution_CachesUntilSourceChanges()
    {
        var workspace = TestHarness.CreateWorkspace();

        var solution1 = await workspace.GetSolutionAsync(CancellationToken.None);
        var solution2 = await workspace.GetSolutionAsync(CancellationToken.None);

        Assert.Same(solution1, solution2);
    }
}