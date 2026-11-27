using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

/// <summary>Builds Phase 1 services against the SampleApp fixture solution.</summary>
internal static class TestHarness
{
    public static string FixtureRoot { get; } = FindFixtureRoot();

    public static SolutionWorkspace CreateWorkspace() =>
        new(Options.Create(new TargetAppOptions { SolutionRoot = FixtureRoot }));

    public static SolutionWorkspace CreateWorkspace(string solutionRoot) =>
        new(Options.Create(new TargetAppOptions { SolutionRoot = solutionRoot }));

    public static SolutionOverviewService CreateOverviewService() =>
        new(Options.Create(new TargetAppOptions { SolutionRoot = FixtureRoot }), CreateWorkspace());

    public static SourceCodeReaderService CreateReaderService() =>
        new(Options.Create(new TargetAppOptions { SolutionRoot = FixtureRoot }), CreateWorkspace());

    public static CallGraphService CreateCallGraphService() =>
        new(CreateWorkspace());

    public static CodeSearchService CreateCodeSearchService()
    {
        var workspace = CreateWorkspace();
        var target = Options.Create(new TargetAppOptions { SolutionRoot = FixtureRoot });
        return new CodeSearchService(
            Options.Create(new CodeSearchOptions()),
            workspace,
            new SourceCodeReaderService(target, workspace),
            new TestDiscoveryService(workspace));
    }

    private static string FindFixtureRoot()
    {
        // Locate the repository root (contains AgentMcpHelper.slnx), then the source fixture directory.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AgentMcpHelper.slnx")))
            dir = dir.Parent;
        if (dir is null)
            throw new DirectoryNotFoundException("Repository root (AgentMcpHelper.slnx) not found");

        var fixture = Path.Combine(dir.FullName, "tests", "AgentSession.MCP.SourceCodeAnalysis.Tests", "Fixtures", "SampleApp");
        return Directory.Exists(fixture)
            ? fixture
            : throw new DirectoryNotFoundException($"SampleApp fixture not found at {fixture}");
    }
}