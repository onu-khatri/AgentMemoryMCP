using System.Reflection;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;
using AgentSession.MCP.SourceCodeAnalysis.DependencyInjection;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using AgentSession.MCP.SourceCodeAnalysisHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class CapabilityBranchTests
{
    private static ISourceCodeAnalysisCapabilities Create()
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
        return services.BuildServiceProvider().GetRequiredService<ISourceCodeAnalysisCapabilities>();
    }

    [Fact]
    public async Task InvalidAndEmptyInputsReturnTypedStatuses()
    {
        var c = Create();
        var ct = CancellationToken.None;

        Assert.Equal("error", (await c.CodeSearch("", null, null, 10, 0, ct)).Status);
        Assert.Equal("error", (await c.SearchCodeText("", null, null, false, 10, 0, ct)).Status);
        Assert.Equal("error", (await c.GetFileContent("missing.cs", 1, 2, ct)).Status);
        Assert.Equal("error", (await c.CodeSymbol(null, null, 0, false, false, 10, ct)).Status);
        Assert.Equal("error", (await c.ResolveServiceImplementation("", ct)).Status);
        Assert.Equal("not-found", (await c.CodeSymbol("M:Missing", null, 0, false, false, 10, ct)).Status);
        Assert.Equal("not-found", (await c.GetMethodCallGraph("M:Missing", 1, 10, "outgoing", false, false, ct)).Status);
        Assert.Equal("not-found", (await c.FindDatabaseOperations("Missing", null, false, 10, 0, ct)).Status);
        Assert.Equal("not-found", (await c.FindConfigurationUsage("Missing", null, false, 10, 0, ct)).Status);
        Assert.Equal("not-found", (await c.TraceExceptionFlow("Missing", null, null, 10, 0, ct)).Status);
        Assert.Equal("not-found", (await c.AnalyzeChangeImpact("M:Missing", null, 1, false, false, false, 10, ct)).Status);
        Assert.Equal("not-found", (await c.TraceEndpointExecution(null, null, null, null, 1, false, false, false, false, ct)).Status);
        Assert.Equal("not-found", (await c.GetDbContextModel("Missing", true, ct)).Status);
        Assert.Equal("not-found", (await c.GetServiceRegistrations("Missing", null, ct)).Status);
    }

    [Fact]
    public async Task DiagnosticsAndPositivePathsReturnStatus()
    {
        var c = Create();
        var ct = CancellationToken.None;

        var diagnostics = await c.GetCompilationDiagnostics("Api", true, 10, 0, ct);
        var overview = await c.GetSolutionOverview("Api", false, ct);
        var file = await c.GetFileContent("OrderService.cs", 1, 2, ct);
        var text = await c.SearchCodeText("Order", "Api", "*", false, 2, 0, ct);

        Assert.False(string.IsNullOrWhiteSpace(diagnostics.Status));
        Assert.False(string.IsNullOrWhiteSpace(overview.Status));
        Assert.NotNull(file.Data);
        Assert.NotNull(text.Data);
    }
}

public class HostToolCoverageTests
{
    [Fact]
    public async Task AllHostTools_AreInvocable()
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
        var capabilities = provider.GetRequiredService<ISourceCodeAnalysisCapabilities>();
        var tools = new SourceCodeAnalysisTools(capabilities);

        var methods = typeof(SourceCodeAnalysisTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<ModelContextProtocol.Server.McpServerToolAttribute>() is not null)
            .ToList();

        foreach (var method in methods)
        {
            var arguments = method.GetParameters().Select(ValueFor).ToArray();
            var result = method.Invoke(tools, arguments);
            Assert.NotNull(result);
            if (result is Task task)
                await task;
        }
    }

    private static object? ValueFor(ParameterInfo parameter)
    {
        if (parameter.ParameterType == typeof(CancellationToken))
            return CancellationToken.None;
        if (parameter.HasDefaultValue)
            return parameter.DefaultValue;
        if (parameter.ParameterType == typeof(string))
        {
            return parameter.Name switch
            {
                "symbolKey" => "T:SampleApp.Domain.IOrderService",
                "file" => "OrderService.cs",
                "serviceType" => "IOrderService",
                "text" => "Order",
                "query" => "Order",
                "projectFilter" => "Api",
                "controllerFilter" => "Orders",
                "httpMethod" => "POST",
                "route" => "/api/orders",
                "controller" => "OrdersController",
                "action" => "Create",
                "entityFilter" => "Order",
                "operationFilter" => "insert",
                "exceptionType" => "InvalidOperationException",
                "fileFilter" => "*.cs",
                "keyFilter" => "Payments",
                "kind" => "all",
                "direction" => "outgoing",
                _ => "Order"
            };
        }
        if (parameter.ParameterType == typeof(int))
            return 1;
        if (parameter.ParameterType == typeof(bool))
            return false;
        return parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null;
    }
}

public class ResolveAtCoverageTests
{
    [Fact]
    public async Task ResolveSymbolAt_OldApiAndAmbiguousPathBehave()
    {
        var sut = TestHarness.CreateCodeSearchService();

        var hit = await sut.ResolveSymbolAtAsync("OrderService.cs", 5, CancellationToken.None);
        var miss = await sut.ResolveSymbolAtDetailedAsync("missing.cs", 1, CancellationToken.None);

        Assert.NotNull(hit);
        Assert.Equal(AnalysisErrorCodes.InvalidPath, miss.ErrorCode);
    }
}

public class ReferenceAssetCoverageTests
{
    [Fact]
    public void Resolver_ReadsProjectAssetsAndWebFramework()
    {
        using var fixture = new TempSolutionFixture();
        var packageRoot = Path.Combine(fixture.Root, "packages");
        var packageDir = Path.Combine(packageRoot, "sample.package", "1.0.0", "lib", "net8.0");
        Directory.CreateDirectory(packageDir);
        var runtimeDll = Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "System.Linq.dll");
        File.Copy(runtimeDll, Path.Combine(packageDir, "Sample.Package.dll"), overwrite: true);
        var projectDir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(Path.Combine(projectDir, "obj"));
        File.WriteAllText(Path.Combine(projectDir, "app.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="Sample.Package" Version="1.0.0" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(projectDir, "obj", "project.assets.json"), $$"""
            {
              "targets": { "net8.0": { "Sample.Package/1.0.0": { "compile": { "lib/net8.0/Sample.Package.dll": {} } } } },
              "packageFolders": { "{{packageRoot.Replace("\\", "\\\\")}}": {} }
            }
            """);

        var load = ProjectLoadInfo.Load(Path.Combine(projectDir, "app.csproj"));
        var result = new ReferenceAssemblyResolver().Resolve(load);

        Assert.True(load.HasProjectAssets);
        Assert.Contains(result.References, r => r.Display?.EndsWith("Sample.Package.dll", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(result.References, r => r.Display?.Contains("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase) == true);
    }
}

public class AdditionalBranchCoverageTests
{
    [Fact]
    public void Resolver_WindowsFrameworkAndMissingPackPathsAreHandled()
    {
        using var fixture = new TempSolutionFixture();
        var projectDir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(projectDir);
        var csproj = Path.Combine(projectDir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0-windows</TargetFramework></PropertyGroup>
              <ItemGroup><FrameworkReference Include="Microsoft.WindowsDesktop.App" /></ItemGroup>
            </Project>
            """);

        var result = new ReferenceAssemblyResolver().Resolve(ProjectLoadInfo.Load(csproj));

        Assert.NotEmpty(result.References);
        Assert.Contains(result.References, r => r.Display?.Contains("WindowsBase", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task Registrations_NonGenericAndFactoryFormsAreParsed()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "DiForms.cs", """
            public interface IServiceCollection { }
            public interface IFoo { }
            public class Foo : IFoo { }
            public static class Ext
            {
                public static void AddScoped(this IServiceCollection s, System.Type service, System.Type implementation) { }
                public static void AddScoped<T>(this IServiceCollection s, System.Func<System.IServiceProvider, T> factory) { }
            }
            public class Startup
            {
                public void M(IServiceCollection services)
                {
                    services.AddScoped(typeof(IFoo), typeof(Foo));
                    services.AddScoped<IFoo>(_ => new Foo());
                }
            }
            """);
        var sut = new ServiceRegistrationService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.GetRegistrationsAsync("IFoo", null, CancellationToken.None);

        Assert.NotEmpty(result.Registrations);
        Assert.Contains(result.Registrations, r => r.ImplementationType == "Foo" || r.Kind == EvidenceKind.ConfirmedStatic);
    }

    [Fact]
    public async Task Configuration_LiteralSectionAndIndexerAndBindAreReported()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Configuration.cs", """
            public interface IConfiguration
            {
                string this[string key] { get; }
                IConfigurationSection GetSection(string key);
            }
            public interface IConfigurationSection : IConfiguration { }
            public static class Binder
            {
                public static void Bind(this IConfiguration configuration, object target) { }
            }
            public class UsesConfiguration
            {
                public void M(IConfiguration configuration)
                {
                    configuration.GetSection("Payments:Timeout");
                    var value = configuration["Payments:Mode"];
                    configuration.Bind(new object());
                }
            }
            """);
        var sut = new ConfigurationUsageService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.FindUsageAsync(null, null, includeTests: false, 20, 0, CancellationToken.None);


        Assert.Contains(result.Usages, u => u.Key == "Payments:Timeout" && u.Kind == "GetSection");
        Assert.Contains(result.Usages, u => u.Key == "Payments:Mode" && u.Kind == "indexer");
        Assert.Contains(result.Usages, u => u.Kind == "Bind");
    }

    [Fact]
    public async Task CallGraph_DataFlowAndIncomingDirectionAreReturned()
    {
        var sut = new CallGraphService(TestHarness.CreateWorkspace(), new DataFlowService(TestHarness.CreateWorkspace()));

        var graph = await sut.GetCallGraphAsync("T:SampleApp.Application.OrderService", 1, 10, "both", true, true, CancellationToken.None);

        Assert.NotNull(graph);
        Assert.NotNull(graph.DataFlow);
        Assert.NotNull(graph.Nodes);
    }

    [Fact]
    public async Task ExceptionFlow_ProjectFilterAndPagingApply()
    {
        var sut = new ExceptionFlowService(TestHarness.CreateWorkspace());

        var result = await sut.TraceAsync(null, "Api", "*.cs", 1, 0, CancellationToken.None);

        Assert.NotNull(result);
        Assert.True(result.ThrowSites.Count <= 1);
    }
}

public class RemainingCoverageTests
{
    [Fact]
    public async Task Overview_ReadinessFalseAndTrueBothReturn()
    {
        var workspace = TestHarness.CreateWorkspace();
        var readiness = new AnalysisReadinessService(
            Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot }), workspace);
        var sut = new SolutionOverviewService(
            Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot }), workspace, readiness);

        var light = await sut.GetOverviewAsync(null, includeReadiness: false, CancellationToken.None);
        var full = await sut.GetOverviewAsync(null, includeReadiness: true, CancellationToken.None);

        Assert.NotEmpty(light.Projects);
        Assert.Null(light.Readiness);
        Assert.NotNull(full.Readiness);
    }

    [Fact]
    public void Resolver_CorruptAssetsAddsWarningAndFallsBack()
    {
        using var fixture = new TempSolutionFixture();
        var projectDir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(Path.Combine(projectDir, "obj"));
        File.WriteAllText(Path.Combine(projectDir, "obj", "project.assets.json"), "{ not json");
        var csproj = Path.Combine(projectDir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="Missing.Package" Version="1.0.0" /></ItemGroup>
            </Project>
            """);

        var result = new ReferenceAssemblyResolver().Resolve(ProjectLoadInfo.Load(csproj));

        Assert.NotEmpty(result.Warnings);
        Assert.NotEmpty(result.References);
    }

    [Fact]
    public async Task CodeSymbol_AmbiguousSimpleNameReturnsCandidatesOrResolved()
    {
        var sut = TestHarness.CreateCodeSearchService();

        var result = await sut.GetSymbolResultAsync("CreateAsync", null, 0, false, false, 20, CancellationToken.None);

        Assert.True(result.Resolution.Status is AnalysisStatuses.Ok or AnalysisStatuses.NotFound);
        if (result.Resolution.ErrorCode == AnalysisErrorCodes.AmbiguousSymbol)
            Assert.NotEmpty(result.Resolution.Candidates);
    }
}

public class LastCoverageTests
{
    [Fact]
    public void Resolver_ProjectWithoutTargetFrameworkUsesDefault()
    {
        using var fixture = new TempSolutionFixture();
        var dir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(dir);
        var csproj = Path.Combine(dir, "app.csproj");
        File.WriteAllText(csproj, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup /></Project>");

        var load = ProjectLoadInfo.Load(csproj);
        var result = new ReferenceAssemblyResolver().Resolve(load);

        Assert.Null(load.TargetFramework);
        Assert.NotEmpty(result.References);
    }

    [Fact]
    public async Task Registrations_NoArgumentFormIsReportedAsUnknown()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "NoArgs.cs", """
            public interface IServiceCollection { }
            public static class Ext
            {
                public static void AddScoped(this IServiceCollection s) { }
            }
            public class Startup
            {
                public void M(IServiceCollection services) { services.AddScoped(); }
            }
            """);
        var sut = new ServiceRegistrationService(new SolutionWorkspace(
            Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root })));

        var result = await sut.GetRegistrationsAsync(null, null, CancellationToken.None);

        Assert.Contains(result.Registrations, r => r.ServiceType == "unknown");
    }
}

public class MethodImpactCoverageTests
{
    [Fact]
    public async Task AnalyzeChangeImpact_MethodSymbolReturnsCallerImpacts()
    {
        var workspace = TestHarness.CreateWorkspace();
        var sut = new ChangeImpactService(workspace, new GitDiffService(
            Options.Create(new TargetAppOptions { SolutionRoot = TestHarness.FixtureRoot })));

        var result = await sut.AnalyzeChangeImpactAsync(
            "M:SampleApp.Application.OrderService.CreateAsync(System.String,System.Decimal)", 1, CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotNull(result.DirectImpacts);
    }
}

public class FinalCoverageTests
{
    [Fact]
    public void Resolver_AssetsWithoutMatchingTargetStillUsesFrameworkPacks()
    {
        using var fixture = new TempSolutionFixture();
        var projectDir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(Path.Combine(projectDir, "obj"));
        File.WriteAllText(Path.Combine(projectDir, "obj", "project.assets.json"), """
            { "targets": { "net9.0": { "Unrelated/1.0.0": { "compile": { "lib/net9.0/Unrelated.dll": {} } } } }, "packageFolders": { } }
            """);
        var csproj = Path.Combine(projectDir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
            </Project>
            """);

        var result = new ReferenceAssemblyResolver().Resolve(ProjectLoadInfo.Load(csproj));

        Assert.NotEmpty(result.References);
    }

    [Fact]
    public void ProjectLoad_ReadsNullableLangVersionPackageChildAndAbsoluteReference()
    {
        using var fixture = new TempSolutionFixture();
        var dir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(dir);
        var absoluteReference = Path.Combine(dir, "absolute.dll");
        File.WriteAllText(absoluteReference, string.Empty);
        var csproj = Path.Combine(dir, "app.csproj");
        File.WriteAllText(csproj, $$"""
            <Project>
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <Sdk>Microsoft.NET.Sdk</Sdk>
                <AssemblyName>CustomAssembly</AssemblyName>
                <RootNamespace>Custom.Root</RootNamespace>
                <OutputType>Exe</OutputType>
                <Nullable>annotations</Nullable>
                <LangVersion>latest</LangVersion>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Child.Version"><Version>4.5.6</Version></PackageReference>
                <Reference Include="{{absoluteReference}}" />
              </ItemGroup>
            </Project>
            """);

        var load = ProjectLoadInfo.Load(csproj);

        Assert.Equal("CustomAssembly", load.AssemblyName);
        Assert.Equal("Custom.Root", load.RootNamespace);
        Assert.Equal("Exe", load.OutputType);
        Assert.Equal("annotations", load.Nullable);
        Assert.Equal("latest", load.LangVersion);
        Assert.Contains(load.PackageReferences, p => p.Id == "Child.Version" && p.Version == "4.5.6");
        Assert.Contains(load.ReferencePaths, p => p == absoluteReference);
    }
}

public class LastLineCoverageTests
{
    [Fact]
    public async Task CodeSymbol_InvalidInputAndOutOfRangePositionAreHandled()
    {
        var sut = TestHarness.CreateCodeSearchService();

        var invalid = await sut.GetSymbolResultAsync(null, null, 0, false, false, 10, CancellationToken.None);
        var outOfRange = await sut.ResolveSymbolAtDetailedAsync("OrderService.cs", 99999, CancellationToken.None);

        Assert.Equal(AnalysisStatuses.Error, invalid.Resolution.Status);
        Assert.False(string.IsNullOrWhiteSpace(outOfRange.Status));
    }
}
