using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class ProjectLoadInfoTests
{
    [Fact]
    public void Load_ReadsFrameworkUsingsReferencesAndPackages()
    {
        using var fixture = new TempSolutionFixture();
        var projectDir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(projectDir);
        File.WriteAllText(Path.Combine(projectDir, "app.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <DefineConstants>DEBUG;TRACE</DefineConstants>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="..\lib\lib.csproj" />
                <PackageReference Include="Example.Package" Version="1.2.3" />
                <FrameworkReference Include="Microsoft.AspNetCore.App" />
              </ItemGroup>
              <ItemGroup>
                <Using Remove="System.IO" />
              </ItemGroup>
            </Project>
            """);

        var load = ProjectLoadInfo.Load(Path.Combine(projectDir, "app.csproj"));

        Assert.Equal("app", load.Name);
        Assert.Equal("net8.0", load.TargetFramework);
        Assert.True(load.ImplicitUsings);
        Assert.Equal("enable", load.Nullable);
        Assert.Contains("DEBUG", load.DefineConstants);
        Assert.Contains(load.ProjectReferences, r => r.Path.EndsWith("lib.csproj"));
        Assert.Contains(load.PackageReferences, p => p.Id == "Example.Package" && p.Version == "1.2.3");
        Assert.Contains("Microsoft.AspNetCore.App", load.FrameworkReferences);
        Assert.Contains("System.IO", load.UsingRemoves);
    }

    [Fact]
    public void Load_UsesCentralPackageVersion()
    {
        using var fixture = new TempSolutionFixture();
        var projectDir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(projectDir);
        var csproj = Path.Combine(projectDir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>
              <ItemGroup><PackageReference Include="Central.Package" /></ItemGroup>
            </Project>
            """);

        var load = ProjectLoadInfo.Load(csproj, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Central.Package"] = "9.9.9"
        });

        Assert.Contains(load.PackageReferences, p => p.Id == "Central.Package" && p.Version == "9.9.9");
    }

    [Fact]
    public void Load_BrokenProject_ReturnsWarning()
    {
        using var fixture = new TempSolutionFixture();
        var path = Path.Combine(fixture.Root, "broken.csproj");
        File.WriteAllText(path, "<Project><PropertyGroup>");

        var load = ProjectLoadInfo.Load(path);

        Assert.NotEmpty(load.Warnings);
    }
}

public class ReferenceAndUsingsTests
{
    [Fact]
    public void Resolver_UsesReferencePackAndExcludesNativeHostAssemblies()
    {
        using var fixture = new TempSolutionFixture();
        var project = Path.Combine(fixture.Root, "app", "app.csproj");
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");

        var load = ProjectLoadInfo.Load(project);
        var result = new ReferenceAssemblyResolver().Resolve(load);

        Assert.NotEmpty(result.References);
        Assert.Contains(result.References, r => r.Display?.EndsWith("System.Runtime.dll", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(result.References, r => r.Display?.EndsWith("coreclr.dll", StringComparison.OrdinalIgnoreCase) == true);
        Assert.DoesNotContain(result.References, r => r.Display?.Contains("AgentSession.MCP.SourceCodeAnalysis", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void GlobalUsings_AddsSdkUsingsAndHonorsRemove()
    {
        using var fixture = new TempSolutionFixture();
        var dir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(dir);
        var csproj = Path.Combine(dir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>net8.0</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <ItemGroup><Using Remove="System.IO" /></ItemGroup>
            </Project>
            """);

        var usings = GlobalUsingsProvider.GetUsings(ProjectLoadInfo.Load(csproj));

        Assert.Contains("System", usings);
        Assert.Contains("Microsoft.AspNetCore.Builder", usings);
        Assert.DoesNotContain("System.IO", usings);
        Assert.Contains("global using System;", GlobalUsingsProvider.BuildSource(ProjectLoadInfo.Load(csproj)));
    }
}

public class AnalysisReadinessServiceTests
{
    [Fact]
    public async Task Readiness_UnavailableForMissingRoot()
    {
        var options = Options.Create(new TargetAppOptions { SolutionRoot = "C:/does/not/exist" });
        var sut = new AnalysisReadinessService(options, new SolutionWorkspace(options));

        var result = await sut.GetAsync(CancellationToken.None);

        Assert.Equal(AnalysisStatuses.Unavailable, result.Status);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task Readiness_OkForCleanTemporaryProject()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { public int Value => 1; }");
        var options = Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root });
        var sut = new AnalysisReadinessService(options, new SolutionWorkspace(options));

        var result = await sut.GetAsync(CancellationToken.None);

        Assert.Equal(AnalysisStatuses.Ok, result.Status);
        Assert.Equal(1, result.ProjectCount);
    }

    [Fact]
    public async Task Readiness_DegradedForBrokenSource()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Broken.cs", "public class Broken { MissingType Field; }");
        var options = Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root });
        var sut = new AnalysisReadinessService(options, new SolutionWorkspace(options));

        var result = await sut.GetAsync(CancellationToken.None);

        Assert.Equal(AnalysisStatuses.Degraded, result.Status);
        Assert.True(result.CompilationErrorCount > 0);
    }

    [Fact]
    public async Task Readiness_ProjectFilterScopesCompilation()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("clean");
        fixture.AddSource("clean", "Program.cs", "public class Program { public int Value => 1; }");
        fixture.AddProject("broken");
        fixture.AddSource("broken", "Broken.cs", "public class Broken { MissingType Field; }");
        var options = Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root });
        var sut = new AnalysisReadinessService(options, new SolutionWorkspace(options));

        var clean = await sut.GetAsync("clean", CancellationToken.None);
        var global = await sut.GetAsync(CancellationToken.None);

        Assert.Equal(AnalysisStatuses.Ok, clean.Status);
        Assert.Equal(1, clean.ProjectCount);
        Assert.Equal(AnalysisStatuses.Degraded, global.Status);
    }
}

public class CodeSearchRemediationTests
{
    [Fact]
    public async Task Search_FindsSymbolsAcrossProjects()
    {
        var sut = TestHarness.CreateCodeSearchService();

        var results = await sut.SearchSymbolsAsync("IOrderService", "interface", projectFilter: null, 20, 0, CancellationToken.None);

        Assert.Contains(results, r => r.Project == "Domain");
    }

    [Fact]
    public async Task Search_RespectsProjectFilterAndOffset()
    {
        var sut = TestHarness.CreateCodeSearchService();

        var results = await sut.SearchSymbolsAsync("Order", null, "Application", 2, 1, CancellationToken.None);

        Assert.All(results, r => Assert.Equal("Application", r.Project));
        Assert.True(results.Count <= 2);
    }

    [Fact]
    public async Task CodeSymbol_ResolvesDocIdAndFilePositionWithSourceAndTests()
    {
        var sut = TestHarness.CreateCodeSearchService();
        var byKey = await sut.GetSymbolResultAsync("T:SampleApp.Domain.IOrderService", null, 0, true, false, 200, CancellationToken.None);
        var byPosition = await sut.GetSymbolResultAsync(null, "OrderService.cs", 5, true, true, 200, CancellationToken.None);

        Assert.Equal(AnalysisStatuses.Ok, byKey.Resolution.Status);
        Assert.NotNull(byKey.Source);
        Assert.Equal(AnalysisStatuses.Ok, byPosition.Resolution.Status);
        Assert.NotNull(byPosition.Source);
        Assert.NotNull(byPosition.RelatedTests);
    }

    [Fact]
    public async Task CodeSymbol_UnknownKeyReturnsTypedMiss()
    {
        var sut = TestHarness.CreateCodeSearchService();

        var result = await sut.GetSymbolResultAsync("M:Does.Not.Exist", null, 0, false, false, 200, CancellationToken.None);

        Assert.Equal(AnalysisStatuses.NotFound, result.Resolution.Status);
        Assert.Equal(AnalysisErrorCodes.SymbolNotFound, result.Resolution.ErrorCode);
    }
}

public class SourceReaderRemediationTests
{
    [Fact]
    public async Task TextSearch_AcceptsGlobAndOffset()
    {
        var sut = TestHarness.CreateReaderService();

        var first = await sut.SearchCodeTextAsync("Order", null, "*.cs", false, 2, 0, CancellationToken.None);
        var second = await sut.SearchCodeTextAsync("Order", null, "*.cs", false, 2, 2, CancellationToken.None);

        Assert.NotEmpty(first);
        Assert.NotEmpty(second);
        Assert.NotEqual(first[0].File + first[0].Line, second[0].File + second[0].Line);
    }

    [Fact]
    public async Task FileContent_ReportsTotalsAndConsistentTruncation()
    {
        var sut = TestHarness.CreateReaderService();

        var full = await sut.GetFileContentAsync("OrderService.cs", 1, 0, CancellationToken.None);
        var partial = await sut.GetFileContentAsync("OrderService.cs", 1, 1, CancellationToken.None);

        Assert.NotNull(full);
        Assert.NotNull(partial);
        Assert.Equal(full!.TotalLines, full.Lines.Count);
        Assert.False(full.Truncated);
        Assert.True(partial!.Truncated);
        Assert.Equal(2, partial.NextStartLine);
        Assert.False(string.IsNullOrWhiteSpace(partial.Sha256));
    }
}

public class ProjectLoadBranchTests
{
    [Fact]
    public void Load_MultiTargetReferenceCompileAndUsingItemsAreRead()
    {
        using var fixture = new TempSolutionFixture();
        var dir = Path.Combine(fixture.Root, "app");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "extra.cs"), "public class Extra { }");
        var csproj = Path.Combine(dir, "app.csproj");
        File.WriteAllText(csproj, """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFrameworks>net8.0;net9.0</TargetFrameworks></PropertyGroup>
              <ItemGroup>
                <Reference Include="local"><HintPath>local.dll</HintPath></Reference>
                <Compile Include="extra.cs" />
                <Using Include="System.Text" />
              </ItemGroup>
            </Project>
            """);

        var load = ProjectLoadInfo.Load(csproj);

        Assert.Equal("net8.0", load.TargetFramework);
        Assert.True(load.TargetFrameworks.Count >= 2);
        Assert.NotEmpty(load.Warnings);
        Assert.Contains(load.ReferencePaths, p => p.EndsWith("local.dll"));
        Assert.Contains(load.CompileItems, c => c.Include == "extra.cs");
        Assert.Contains("System.Text", load.UsingIncludes);
    }
}

public class CentralAndWorkspaceCoverageTests
{
    [Fact]
    public void CentralPackageVersions_InvalidPropsReturnsEmpty()
    {
        using var fixture = new TempSolutionFixture();
        File.WriteAllText(Path.Combine(fixture.Root, "Directory.Packages.props"), "<Project>");

        var versions = ProjectLoadInfo.LoadCentralPackageVersions(fixture.Root);

        Assert.Empty(versions);
    }

    [Fact]
    public void Workspace_WarningsAndProjectLookupAreAvailable()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");
        var workspace = new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));

        var infos = workspace.GetProjectInfos();
        var owner = workspace.GetProjectNameForFile(Path.Combine(fixture.Root, "app", "Program.cs"));

        Assert.Single(infos);
        Assert.Equal("app", owner);
        Assert.NotNull(workspace.Warnings);
    }
}

public class WorkspaceBoundaryCoverageTests
{
    [Fact]
    public void GetProjectNameForFile_UnmatchedPathFallsBackToFirstProject()
    {
        using var fixture = new TempSolutionFixture();
        fixture.AddProject("app");
        fixture.AddSource("app", "Program.cs", "public class Program { }");
        var workspace = new SolutionWorkspace(Options.Create(new TargetAppOptions { SolutionRoot = fixture.Root }));

        var owner = workspace.GetProjectNameForFile(Path.Combine(fixture.Root, "outside", "Other.cs"));

        Assert.Equal("app", owner);
    }
}
