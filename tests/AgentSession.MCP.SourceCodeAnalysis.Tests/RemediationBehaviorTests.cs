using System.Diagnostics;
using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Catalog;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;
using AgentSession.MCP.SourceCodeAnalysis.DependencyInjection;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class GitDiffRemediationTests
{
    [Fact]
    public async Task GetChangedFiles_IncludesUntrackedFiles()
    {
        using var fixture = new TempSolutionFixture();
        if (!Run(fixture.Root, "init"))
            return;
        Run(fixture.Root, "config", "user.email", "test@example.com");
        Run(fixture.Root, "config", "user.name", "test");
        File.WriteAllText(Path.Combine(fixture.Root, "tracked.cs"), "class Tracked { }");
        Run(fixture.Root, "add", "tracked.cs");
        Run(fixture.Root, "commit", "-m", "init");
        File.WriteAllText(Path.Combine(fixture.Root, "untracked.cs"), "class Untracked { }\nclass Extra { }");

        var sut = new GitDiffService(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));
        var files = await sut.GetChangedFilesAsync(null, CancellationToken.None);

        Assert.Contains(files, f => f.Path == "untracked.cs" && f.ChangedLines.Count >= 2);
        Assert.Null(sut.LastError);
    }

    [Fact]
    public async Task GetChangedFiles_InvalidRevisionReportsError()
    {
        using var fixture = new TempSolutionFixture();
        if (!Run(fixture.Root, "init"))
            return;
        var sut = new GitDiffService(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));

        var files = await sut.GetChangedFilesAsync("not-a-real-revision", CancellationToken.None);

        Assert.Empty(files);
        Assert.Equal(AnalysisErrorCodes.InvalidRevision, sut.LastError);
    }

    private static bool Run(string cwd, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo("git")
            {
                WorkingDirectory = cwd,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);
            using var process = Process.Start(psi);
            if (process is null)
                return false;
            process.WaitForExit(15_000);
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}

public class ServiceRegistrationRemediationTests
{
    [Fact]
    public async Task GetRegistrations_IgnoresNonServiceCollectionAddScoped()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Fake.cs", """
            public interface IFake { }
            public class Fake { public void AddScoped<T>() { } }
            public class UsesFake
            {
                public void M(Fake fake) { fake.AddScoped<IFake>(); }
            }
            """);
        var sut = new ServiceRegistrationService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.GetRegistrationsAsync("IFake", null, CancellationToken.None);

        Assert.DoesNotContain(result.Registrations, r => r.ImplementationType == "IFake");
    }
}

public class DatabaseOperationRemediationTests
{
    [Fact]
    public async Task FindOperations_IgnoresListAdd()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "ListUsage.cs", """
            using System.Collections.Generic;
            public class ListUsage { public void M() { var items = new List<int>(); items.Add(1); } }
            """);
        var sut = new DbContextModelService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.FindOperationsAsync(null, null, includeTests: false, 100, 0, CancellationToken.None);

        Assert.DoesNotContain(result.Operations, o => o.Operation == "insert");
    }
}

public class ConfigurationUsageRemediationTests
{
    [Fact]
    public async Task FindUsage_IgnoresNonConfigurationIndexer()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "DtoUsage.cs", """
            public class Dto { public string this[string key] => key; }
            public class UsesDto { public string M(Dto dto) => dto["Connection"]; }
            """);
        var sut = new ConfigurationUsageService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.FindUsageAsync("Connection", null, includeTests: true, 100, 0, CancellationToken.None);

        Assert.DoesNotContain(result.Usages, u => u.Kind == "indexer");
    }
}

public class EndpointCatalogRemediationTests
{
    [Fact]
    public async Task SearchRoutes_ReturnsControllerAndAuthorization()
    {
        var root = TestHarness.FixtureRoot;
        var options = Options.Create(new TargetAppOptions { SolutionRoot = root, ControllersPath = "Api" });
        var workspace = new SolutionWorkspace(options);
        var scanner = new ControllerScanner(options);
        var sut = new EndpointCatalogService(scanner, new AuthorizationService(workspace, scanner));

        var result = await sut.SearchAsync("Orders", null, null, includeAuthorization: true,
            groupByController: true, CancellationToken.None);

        Assert.NotEmpty(result.Routes);
        Assert.Contains(result.Routes, r => r.Controller == "OrdersController");
        Assert.NotEmpty(result.Controllers);
    }
}

public class CapabilityStatusTests
{
    [Fact]
    public async Task EmptySearch_IsNotFoundAndLowConfidence()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = TestHarness.FixtureRoot
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSourceCodeAnalysisModule(configuration);
        using var provider = services.BuildServiceProvider();
        var capabilities = provider.GetRequiredService<ISourceCodeAnalysisCapabilities>();

        var result = await capabilities.CodeSearch("zzz-no-such-symbol", "all", null, 10, 0, CancellationToken.None);

        Assert.Empty(result.Data!);
        Assert.Equal(AnalysisStatuses.NotFound, result.Status);
        Assert.Equal("low", result.Confidence);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task AllCapabilities_ReturnStatusAndWarningsWhenEmpty()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = TestHarness.FixtureRoot,
                ["TargetApp:ControllersPath"] = "Api"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSourceCodeAnalysisModule(configuration);
        using var provider = services.BuildServiceProvider();
        var c = provider.GetRequiredService<ISourceCodeAnalysisCapabilities>();
        var ct = CancellationToken.None;

        var overview = await c.GetSolutionOverview(null, true, ct);
        var file = await c.GetFileContent("OrderService.cs", 1, 2, ct);
        var text = await c.SearchCodeText("Order", null, "*.cs", false, 5, 0, ct);
        var graph = await c.GetMethodCallGraph("T:SampleApp.Domain.IOrderService", 2, 20, "outgoing", true, true, ct);
        var routes = await c.SearchRuntimeRoutes("Orders", null, null, true, true, ct);
        var trace = await c.TraceEndpointExecution("POST", "/api/orders", null, null, 2, true, true, true, true, ct);
        var registrations = await c.GetServiceRegistrations("IOrderService", null, ct);
        var resolution = await c.ResolveServiceImplementation("IOrderService", ct);
        var db = await c.GetDbContextModel(null, true, ct);
        var ops = await c.FindDatabaseOperations(null, null, false, 10, 0, ct);
        var impact = await c.AnalyzeChangeImpact("T:SampleApp.Domain.IOrderService", null, 2, true, true, true, 20, ct);
        var diagnostics = await c.GetCompilationDiagnostics("Api", false, 10, 0, ct);
        var exceptions = await c.TraceExceptionFlow(null, null, null, 10, 0, ct);
        var configurationUsage = await c.FindConfigurationUsage(null, null, false, 10, 0, ct);
        var symbol = await c.CodeSymbol("T:SampleApp.Domain.IOrderService", null, 0, true, true, 20, ct);

        foreach (var result in new object[]
                 {
                     overview, file, text, graph, routes, trace, registrations, resolution, db, ops,
                     impact, diagnostics, exceptions, configurationUsage, symbol
                 })
        {
            var status = result.GetType().GetProperty("Status")?.GetValue(result) as string;
            Assert.False(string.IsNullOrWhiteSpace(status));
        }
    }
}
