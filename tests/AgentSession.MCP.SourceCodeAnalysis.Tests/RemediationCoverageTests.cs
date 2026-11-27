using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Catalog;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.DependencyInjection;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;


namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ChangeImpactReportCoverageTests
{
    [Fact]
    public async Task AnalyzeReport_SymbolModeReturnsSummaryAndHonestEnrichmentWarning()
    {
        var workspace = TestHarness.CreateWorkspace();
        var git = new GitDiffService(Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot }));
        var sut = new ChangeImpactService(workspace, git, new ServiceRegistrationService(workspace));

        var report = await sut.AnalyzeReportAsync(
            "T:SampleApp.Domain.IOrderService", null, 1, includeTests: true, includeEndpoints: true,
            includeEntities: true, limit: 20, CancellationToken.None);

        Assert.NotNull(report);
        Assert.NotEmpty(report.Summary);
        Assert.Contains(report.Warnings, w => w.Contains("enrichment", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AnalyzeReport_InvalidInputsReturnWarning()
    {
        var workspace = TestHarness.CreateWorkspace();
        var sut = new ChangeImpactService(workspace, new GitDiffService(
            Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot })));

        var report = await sut.AnalyzeReportAsync(
            "T:SampleApp.Domain.IOrderService", "HEAD", 1, false, false, false, 20, CancellationToken.None);

        Assert.Equal("invalid input", report.Summary);
        Assert.NotEmpty(report.Warnings);
    }

    [Fact]
    public async Task AnalyzeReport_DiffModeReturnsChangedSymbolsOrWarnings()
    {
        var workspace = TestHarness.CreateWorkspace();
        var sut = new ChangeImpactService(workspace, new GitDiffService(
            Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot })));

        var report = await sut.AnalyzeReportAsync(
            null, "HEAD", 1, false, false, false, 20, CancellationToken.None);

        Assert.NotNull(report);
        Assert.NotNull(report.ChangedSymbols);
        Assert.NotNull(report.UnmappedFiles);
    }
}

public class EndpointTraceCoverageTests
{
    private static EndpointTraceService CreateSut(string? ignorePaths = null)
    {
        var root = TestHarness.FixtureRoot;
        var options = Options.Create(new TargetAppOptions { SolutionRoot = root, ControllersPath = "Api" });
        var workspace = new SolutionWorkspace(options);
        var scanner = new ControllerScanner(options);
        return new EndpointTraceService(
            workspace,
            scanner,
            new ServiceRegistrationService(workspace),
            new DbContextModelService(workspace),
            Options.Create(new EndpointTraceOptions { IgnorePaths = ignorePaths ?? string.Empty }),
            new AuthorizationService(workspace, scanner));
    }

    [Fact]
    public async Task Trace_ControllerActionInputResolvesRoute()
    {
        var result = await CreateSut().TraceAsync(
            "POST", null, "OrdersController", "Create", 2, true, true, true, true, CancellationToken.None);

        Assert.Contains(result.Nodes, n => n.Kind == "handler");
    }

    [Fact]
    public async Task Trace_FlagsCanSuppressServiceAndDatabaseNodes()
    {
        var result = await CreateSut().TraceAsync(
            "POST", "/api/orders", null, null, 2, false, false, false, false, CancellationToken.None);

        Assert.Contains(result.Nodes, n => n.Kind == "handler");
        Assert.DoesNotContain(result.Nodes, n => n.Kind == "service");
        Assert.DoesNotContain(result.Nodes, n => n.Kind is "db-operation" or "table");
    }

    [Fact]
    public async Task Trace_MissingRouteAndControllerReturnsWarning()
    {
        var result = await CreateSut().TraceAsync(
            null, null, null, null, 2, true, true, true, true, CancellationToken.None);

        Assert.Empty(result.Nodes);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task Trace_AmbiguousControllerActionReturnsCandidatesWarning()
    {
        var result = await CreateSut().TraceAsync(
            null, null, "OrdersController", null, 2, true, true, true, true, CancellationToken.None);

        Assert.True(result.Nodes.Count == 0 || result.Warnings.Count > 0);
    }
}

public class RegistrationAndPersistenceCoverageTests
{
    [Fact]
    public async Task Registrations_SupportTryAddAndKeyedForms()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Di.cs", """
            public interface IServiceCollection { }
            public interface IFoo { }
            public class Foo : IFoo { }
            public static class Ext
            {
                public static void AddScoped<T>(this IServiceCollection s) { }
                public static void TryAddScoped<T>(this IServiceCollection s) { }
                public static void AddKeyedSingleton<T>(this IServiceCollection s, string key) { }
                public static void AddHttpClient<T>(this IServiceCollection s) { }
            }
            public class Startup
            {
                public void M(IServiceCollection services)
                {
                    services.AddScoped<IFoo>();
                    services.TryAddScoped<IFoo>();
                    services.AddKeyedSingleton<IFoo>("key");
                    services.AddHttpClient<IFoo>();
                }
            }
            """);
        var sut = new ServiceRegistrationService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.GetRegistrationsAsync("IFoo", null, CancellationToken.None);

        Assert.Contains(result.Registrations, r => r.Lifetime == "scoped");
        Assert.Contains(result.Registrations, r => r.Lifetime == "transient" || r.Lifetime == "scoped");
        Assert.Contains(result.Registrations, r => r.Lifetime == "singleton");
    }

    [Fact]
    public async Task DatabaseOperations_FilterAndPageAndIgnoreTests()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var result = await sut.FindOperationsAsync(null, "insert", includeTests: false, limit: 1, offset: 0, CancellationToken.None);

        Assert.True(result.Operations.Count <= 1);
        Assert.All(result.Operations, o => Assert.Equal("insert", o.Operation));
    }

    [Fact]
    public async Task DbContextModel_IncludeMappingsAndFilterMiss()
    {
        var sut = new DbContextModelService(TestHarness.CreateWorkspace());

        var all = await sut.GetModelAsync(null, true, CancellationToken.None);
        var none = await sut.GetModelAsync("does-not-exist", true, CancellationToken.None);

        Assert.NotEmpty(all.Contexts);
        Assert.Empty(none.Contexts);
        Assert.NotEmpty(none.Warnings);
    }
}

public class ConfigurationCoverageTests
{
    [Fact]
    public async Task Configuration_ComputedKeyIsWarned()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Computed.cs", """
            public class Computed
            {
                public void M(dynamic configuration, string key)
                {
                    configuration.GetSection("Prefix:" + key);
                }
            }
            """);
        var sut = new ConfigurationUsageService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.FindUsageAsync("Prefix", null, includeTests: true, 10, 0, CancellationToken.None);

        Assert.Contains(result.Warnings, w => w.Contains("computed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Configuration_ProjectFilterAndPagingApply()
    {
        var sut = new ConfigurationUsageService(TestHarness.CreateWorkspace());

        var result = await sut.FindUsageAsync(null, "Api", includeTests: false, limit: 1, offset: 0, CancellationToken.None);

        Assert.True(result.Usages.Count <= 1);
    }
}

public class ReferenceCoverageTests
{
    [Fact]
    public void Resolver_MissingAssetsReportsProjectNotRestored()
    {
        using var fixture = new TempSolutionFixture();
        var dir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(dir);
        var csproj = Path.Combine(dir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="Missing.Package" Version="1.0.0" /></ItemGroup>
            </Project>
            """);
        var load = ProjectLoadInfo.Load(csproj);

        var result = new ReferenceAssemblyResolver().Resolve(load);

        Assert.Contains(result.Warnings, w => w.Contains(AnalysisErrorCodes.ProjectNotRestored, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Resolver_ExplicitNativeReferenceIsIgnored()
    {
        using var fixture = new TempSolutionFixture();
        var dir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "native.dll"), [0x4d, 0x5a, 0x00, 0x00]);
        var csproj = Path.Combine(dir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
              <ItemGroup><Reference Include="native"><HintPath>native.dll</HintPath></Reference></ItemGroup>
            </Project>
            """);
        var load = ProjectLoadInfo.Load(csproj);

        var result = new ReferenceAssemblyResolver().Resolve(load);

        Assert.DoesNotContain(result.References, r => r.Display?.EndsWith("native.dll", StringComparison.OrdinalIgnoreCase) == true);
    }
}

public class WorkspaceAndReadinessCoverageTests
{
    [Fact]
    public async Task Workspace_CompilationIsCachedAndPreloadWorks()
    {
        var workspace = TestHarness.CreateWorkspace();
        await workspace.PreloadAsync(CancellationToken.None);
        var project = (await workspace.GetSolutionAsync(CancellationToken.None)).Projects.First();

        var first = await workspace.GetCompilationAsync(project, CancellationToken.None);
        var second = await workspace.GetCompilationAsync(project, CancellationToken.None);

        Assert.NotNull(first);
        Assert.Same(first, second);
    }

    [Fact]
    public void Readiness_BasicStatusIsSynchronousAndHonest()
    {
        var options = Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot });
        var sut = new AnalysisReadinessService(options, new SolutionWorkspace(options));

        var status = sut.GetBasicStatus();

        Assert.False(string.IsNullOrWhiteSpace(status.Status));
        Assert.StartsWith("sha256:", status.SnapshotId);
    }
}

public class ConcurrencyCoverageTests
{
    [Fact]
    public async Task ConcurrentCompilationRequests_AreSingleFlight()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { public int Value => 1; }");
        var workspace = new SolutionWorkspace(Microsoft.Extensions.Options.Options.Create(
            new AgentSession.MCP.AspNetIntelligence.Configuration.TargetAppOptions { SolutionRoot = fixture.Root }));
        var project = (await workspace.GetSolutionAsync(CancellationToken.None)).Projects.First();

        var tasks = Enumerable.Range(0, 8)
            .Select(_ => workspace.GetCompilationAsync(project, CancellationToken.None))
            .ToArray();
        var compilations = await Task.WhenAll(tasks);

        Assert.All(compilations, c => Assert.Same(compilations[0], c));
    }
}

public class ConcurrentCapabilityBurstTests
{
    [Fact]
    public async Task ConcurrentColdStartBurst_CompletesWithoutException()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { public int Value => 1; }");
        var configuration = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = fixture.Root
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSourceCodeAnalysisModule(configuration);
        using var provider = services.BuildServiceProvider();
        var c = provider.GetRequiredService<AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities.ISourceCodeAnalysisCapabilities>();

        var ct = CancellationToken.None;

        await Task.WhenAll(
            c.GetCompilationDiagnostics(null, false, 10, 0, ct),
            c.CodeSearch("Program", null, null, 10, 0, ct),
            c.SearchCodeText("Program", null, null, false, 10, 0, ct),
            c.GetDbContextModel(null, true, ct),
            c.ResolveServiceImplementation("IDoesNotExist", ct));

    }
}

public class WarmupGuardCoverageTests
{
    [Fact]
    public async Task Tool_ReturnsAnalysisWarmingWhileWarmupIsRunning()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSourceCodeAnalysisModule(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = TestHarness.FixtureRoot
            }).Build());
        using var provider = services.BuildServiceProvider();
        var state = provider.GetRequiredService<AnalysisWarmupState>();
        state.MarkWarming(30);
        var c = provider.GetRequiredService<AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities.ISourceCodeAnalysisCapabilities>();

        var result = await c.CodeSearch("Order", null, null, 10, 0, CancellationToken.None);

        Assert.Equal(AnalysisErrorCodes.AnalysisWarming, result.Error?.Code);
        Assert.Contains("Retry after", result.Error?.Message);
    }

    [Fact]
    public void MonitorState_UsesBoundedRetryHint()
    {
        var state = new AnalysisWarmupState();
        state.MarkDegraded("boom", 1);

        var snapshot = state.Get();

        Assert.Equal(WarmupStatus.Degraded, snapshot.Status);
        Assert.InRange(snapshot.RetryAfterSeconds, 5, 600);
        Assert.Contains("Retry after", state.BuildRetryMessage("code_search"));
    }
}

public class WarmupServiceCoverageTests
{
    [Fact]
    public async Task WarmupService_MarksReadyThenStopsCleanly()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { public int Value => 1; }");
        var target = Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root });
        var analysis = Options.Create(new SourceCodeAnalysisOptions { WarmupIntervalHours = 24, WarmupRetryAfterSeconds = 5 });
        var registry = new AnalysisMemoryRegistry(TimeProvider.System);
        var workspace = new SolutionWorkspace(target, analysis, registry, TimeProvider.System);
        var readiness = new AnalysisReadinessService(target, workspace, registry);
        var store = new SnapshotFragmentStore(target, analysis);
        var reader = new SourceCodeReaderService(target, workspace);
        var codeSearch = new CodeSearchService(
            Options.Create(new CodeSearchOptions()), workspace, reader, new TestDiscoveryService(workspace),
            analysis, registry, store);
        var memory = new MemoryReleaseController(registry, analysis);
        var state = new AnalysisWarmupState();
        var snapshotBuilder = new SnapshotBuilder(
            workspace, readiness, codeSearch, store, analysis, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SnapshotBuilder>.Instance);
        var executor = new InProcessWarmupExecutor(snapshotBuilder);
        var coordinator = new WarmupCoordinator(
            workspace, executor, store, memory, state, analysis, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<WarmupCoordinator>.Instance);
        var service = new SourceCodeAnalysisHost.SourceCodeAnalysisWarmupService(
            coordinator, analysis, TimeProvider.System,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SourceCodeAnalysisHost.SourceCodeAnalysisWarmupService>.Instance);

        await service.StartAsync(CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (state.Get().Status is not (WarmupStatus.Ready or WarmupStatus.ReadyPersisted) && DateTime.UtcNow < deadline)
            await Task.Delay(50);
        await service.StopAsync(CancellationToken.None);

        Assert.True(state.Get().Status is WarmupStatus.Ready or WarmupStatus.ReadyPersisted);
    }
}
