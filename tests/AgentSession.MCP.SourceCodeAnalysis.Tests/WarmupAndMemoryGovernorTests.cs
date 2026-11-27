using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class AnalysisMemoryRegistryTests
{
    [Fact]
    public void ReleaseLeastRecentlyUsed_EvictsOldestFirst()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var registry = new AnalysisMemoryRegistry(time);
        var loaded = new Dictionary<string, bool> { ["a"] = true, ["b"] = true, ["c"] = true };

        foreach (var key in loaded.Keys.ToList())
        {
            var captured = key;
            registry.Register(
                captured,
                () => loaded[captured],
                () => 100,
                () => loaded[captured] = false);
        }

        registry.Touch("a");
        time.Advance(TimeSpan.FromMinutes(1));
        registry.Touch("b");
        time.Advance(TimeSpan.FromMinutes(1));
        registry.Touch("c");

        var released = registry.ReleaseLeastRecentlyUsed(targetBytes: 150);

        Assert.Equal(2, released);
        Assert.False(loaded["a"]);
        Assert.False(loaded["b"]);
        Assert.True(loaded["c"]);
        Assert.Equal(100, registry.TotalEstimatedBytes);
    }

    [Fact]
    public void ReleaseIdle_ReleasesOnlyArtifactsOlderThanThreshold()
    {
        var time = new MutableTimeProvider(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
        var registry = new AnalysisMemoryRegistry(time);
        var loaded = new Dictionary<string, bool> { ["old"] = true, ["new"] = true };

        foreach (var key in loaded.Keys.ToList())
        {
            var captured = key;
            registry.Register(captured, () => loaded[captured], () => 10, () => loaded[captured] = false);
        }

        registry.Touch("old");
        time.Advance(TimeSpan.FromMinutes(10));
        registry.Touch("new");

        var released = registry.ReleaseIdle(time.GetUtcNow().AddMinutes(-5));

        Assert.Equal(1, released);
        Assert.False(loaded["old"]);
        Assert.True(loaded["new"]);
    }

    [Fact]
    public void ReleaseAll_ClearsEveryLoadedArtifact()
    {
        var registry = new AnalysisMemoryRegistry(TimeProvider.System);
        var loaded = true;
        registry.Register("only", () => loaded, () => 5, () => loaded = false);

        Assert.Equal(1, registry.ReleaseAll());
        Assert.False(loaded);
        Assert.Equal(0, registry.TotalEstimatedBytes);
    }
}

public class SnapshotFragmentStoreTests
{
    [Fact]
    public void ReadinessFragment_RoundTrips()
    {
        using var fixture = new TempSolutionFixture();
        var store = CreateStore(fixture.Root);
        var snapshot = "sha256_abc";
        var readiness = new AnalysisReadinessDto(
            AnalysisStatuses.Ok, snapshot, 1, 2, 0, 0, "restored", "synthetic", []);

        var record = store.SaveReadiness(snapshot, readiness);
        store.WriteManifest(new SnapshotManifest(
            SnapshotFragmentStore.CurrentSchemaVersion, snapshot, DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow, "ready", [record]));

        var loaded = store.TryLoadReadiness(snapshot);

        Assert.NotNull(loaded);
        Assert.Equal(snapshot, loaded!.SnapshotId);
        Assert.Equal(AnalysisStatuses.Ok, loaded.Status);
        Assert.True(store.IsComplete(snapshot));
    }

    [Fact]
    public void LargeSymbolFragment_IsCompressedAndRoundTrips()
    {
        using var fixture = new TempSolutionFixture();
        var store = CreateStore(fixture.Root);
        var snapshot = "sha256_big";
        var entries = Enumerable.Range(0, 4000)
            .Select(i => new SymbolFragmentEntry(
                "Symbol" + i, "class", "Ns", "Type", "Ns.Type.Symbol" + i,
                "Public", "", "C:/src/File.cs", i, 1, "T:Ns.Symbol" + i, "app", "app", "T:Ns.Symbol" + i))
            .ToList();

        var record = store.SaveSymbols(snapshot, new SymbolFragment(snapshot, null, entries));
        store.WriteManifest(new SnapshotManifest(
            SnapshotFragmentStore.CurrentSchemaVersion, snapshot, DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow, "ready", [record]));

        var loaded = store.TryLoadSymbols(snapshot);

        Assert.EndsWith(".json.br", record.RelativePath);
        Assert.NotNull(loaded);
        Assert.Equal(entries.Count, loaded!.Symbols.Count);
    }

    private static SnapshotFragmentStore CreateStore(string root) =>
        new(
            Options.Create(new TargetAppOptions { SolutionRoot = root }),
            Options.Create(new SourceCodeAnalysisOptions { EnableSnapshotFragments = true }));
}

public class WarmupCoordinatorTests
{
    [Fact]
    public async Task ScheduledWarmup_PersistsFragmentsAndReleasesMemory()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { public int Value => 1; }");
        var harness = CreateHarness(fixture.Root, releaseMemory: true);

        await harness.Coordinator.RunScheduledAsync(CancellationToken.None);

        Assert.True(harness.State.Get().Status is WarmupStatus.Ready or WarmupStatus.ReadyPersisted);
        Assert.False(harness.Workspace.IsSnapshotLoaded);
        var manifest = harness.Store.TryReadManifest();
        Assert.NotNull(manifest);
        Assert.Equal("ready", manifest!.Status);
        Assert.Contains(manifest.Fragments, f => f.Name == "readiness");
        Assert.Contains(manifest.Fragments, f => f.Name == "symbols");
        var projects = harness.Store.TryLoadProjects(manifest.SnapshotId);
        Assert.NotNull(projects);
        Assert.Single(projects!.Projects);
        Assert.Contains(projects.SourceFiles, f => f.EndsWith("Program.cs", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ForceWarmup_InsideCooldownIsBlocked()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");
        var harness = CreateHarness(fixture.Root, releaseMemory: true);

        await harness.Coordinator.RunScheduledAsync(CancellationToken.None);
        var result = await harness.Coordinator.ForceAsync(bypassCooldown: false, CancellationToken.None);

        Assert.Equal(WarmupOperationStatuses.Cooldown, result.Status);
        Assert.NotNull(result.NextAllowedAtUtc);
        Assert.True(result.NextAllowedAtUtc > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task ForceWarmup_OutsideCooldownStarts()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");
        var harness = CreateHarness(fixture.Root, releaseMemory: false);

        var result = await harness.Coordinator.ForceAsync(bypassCooldown: false, CancellationToken.None);

        Assert.Equal(WarmupOperationStatuses.Started, result.Status);

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (harness.State.Get().Status is not (WarmupStatus.Ready or WarmupStatus.ReadyPersisted)
               && DateTime.UtcNow < deadline)
            await Task.Delay(50);
    }

    [Fact]
    public async Task CodeSearch_ServesFromPersistedFragmentWithoutRehydrating()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Widget.cs", "namespace Demo; public class PersistedWidget { }");
        var harness = CreateHarness(fixture.Root, releaseMemory: true);

        await harness.Coordinator.RunScheduledAsync(CancellationToken.None);
        Assert.False(harness.Workspace.IsSnapshotLoaded);

        var results = await harness.CodeSearch.SearchSymbolsAsync(
            "PersistedWidget", kind: null, projectFilter: null, limit: 10, offset: 0, CancellationToken.None);

        Assert.Contains(results, r => r.Name == "PersistedWidget");
        Assert.False(harness.Workspace.IsSnapshotLoaded);
    }

    [Fact]
    public async Task Readiness_FilteredRequestUsesPersistedFragmentWithoutRehydrating()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");
        var harness = CreateHarness(fixture.Root, releaseMemory: true);

        await harness.Coordinator.RunScheduledAsync(CancellationToken.None);
        Assert.False(harness.Workspace.IsSnapshotLoaded);

        var readiness = await harness.Readiness.GetAsync("app", CancellationToken.None);

        Assert.NotNull(readiness);
        Assert.Equal(AnalysisStatuses.Ok, readiness.Status);
        Assert.False(harness.Workspace.IsSnapshotLoaded);
    }

    [Fact]
    public async Task ForceWarmup_WhileRunningReturnsInProgress()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");
        var executor = new BlockingWarmupExecutor();
        var harness = CreateHarness(fixture.Root, releaseMemory: false, executor);

        var first = await harness.Coordinator.ForceAsync(bypassCooldown: true, CancellationToken.None);
        var second = await harness.Coordinator.ForceAsync(bypassCooldown: true, CancellationToken.None);

        Assert.Equal(WarmupOperationStatuses.Started, first.Status);
        Assert.Equal(WarmupOperationStatuses.InProgress, second.Status);

        executor.Gate.SetResult(DateTimeOffset.UtcNow);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (harness.State.Get().Status is not (WarmupStatus.Ready or WarmupStatus.ReadyPersisted)
               && DateTime.UtcNow < deadline)
            await Task.Delay(25);
    }

    private static Harness CreateHarness(
        string root, bool releaseMemory, IWarmupExecutor? executor = null)
    {
        var target = Options.Create(new TargetAppOptions { SolutionRoot = root });
        var analysis = Options.Create(new SourceCodeAnalysisOptions
        {
            WarmupIntervalHours = 24,
            MinimumForceWarmupCooldownMinutes = 30,
            ReleaseMemoryAfterWarmup = releaseMemory,
            EnableSnapshotFragments = true,
            ForceGcAfterRelease = false
        });
        var registry = new AnalysisMemoryRegistry(TimeProvider.System);
        var workspace = new SolutionWorkspace(target, analysis, registry, TimeProvider.System);
        var store = new SnapshotFragmentStore(target, analysis);
        var readiness = new AnalysisReadinessService(target, workspace, registry, store);
        var reader = new SourceCodeReaderService(target, workspace);
        var codeSearch = new CodeSearchService(
            Options.Create(new CodeSearchOptions()), workspace, reader, new TestDiscoveryService(workspace),
            analysis, registry, store);
        var memory = new MemoryReleaseController(registry, analysis);
        var state = new AnalysisWarmupState();
        var builder = new SnapshotBuilder(
            workspace, readiness, codeSearch, store, analysis, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SnapshotBuilder>.Instance);
        var effectiveExecutor = executor ?? new InProcessWarmupExecutor(builder);
        var coordinator = new WarmupCoordinator(
            workspace, effectiveExecutor, store, memory, state, analysis, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<WarmupCoordinator>.Instance);
        return new Harness(coordinator, state, store, workspace, codeSearch, readiness);
    }

    private sealed record Harness(
        WarmupCoordinator Coordinator,
        AnalysisWarmupState State,
        SnapshotFragmentStore Store,
        SolutionWorkspace Workspace,
        CodeSearchService CodeSearch,
        AnalysisReadinessService Readiness);

    private sealed class BlockingWarmupExecutor : IWarmupExecutor
    {
        public TaskCompletionSource<DateTimeOffset> Gate { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<DateTimeOffset> ExecuteAsync(
            string snapshotId,
            DateTimeOffset startedAt,
            string reason,
            CancellationToken cancellationToken) => Gate.Task;
    }
}

public class SolutionWorkspaceReleaseTests
{
    [Fact]
    public async Task ReleaseSnapshot_UnloadsAndRebuildsOnDemand()
    {
        var workspace = TestHarness.CreateWorkspace();

        _ = await workspace.GetSolutionAsync(CancellationToken.None);
        Assert.True(workspace.IsSnapshotLoaded);

        workspace.ReleaseSnapshot();
        Assert.False(workspace.IsSnapshotLoaded);

        _ = await workspace.GetSolutionAsync(CancellationToken.None);
        Assert.True(workspace.IsSnapshotLoaded);
    }
}

internal sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now = _now.Add(delta);
}
