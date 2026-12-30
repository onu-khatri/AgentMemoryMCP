using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using AgentSession.MCP.AspNetIntelligence.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class MergedCapabilitiesTests
{
    [Fact]
    public async Task ExecuteApi_DryRun_ReturnsPreviewWithoutNetwork()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = await testing.ExecuteApi(
            "GET", "/api/usecase/GetAllLoansUseCase/GetAllLoans", null, null, null, null,
            dryRun: true, cancellationToken: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal("preview", result.Data!.Mode);
        Assert.True(result.Data.DryRun);
        Assert.Null(result.Data.StatusCode);
        Assert.False(result.Data.BaseUrlConfigured);
        Assert.Equal("/api/usecase/GetAllLoansUseCase/GetAllLoans", result.Data.ResolvedPath);
        Assert.False(result.Data.HasBody);
    }

    [Fact]
    public async Task ExecuteApi_Preview_ReportsHeaderNamesAndBodyMetadata()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = await testing.ExecuteApi(
            "POST", "/api/loans", "{}", "token",
            new Dictionary<string, string> { ["X-Correlation-Id"] = "abc" },
            new Dictionary<string, string> { ["session"] = "s1" },
            dryRun: true, cancellationToken: CancellationToken.None);

        Assert.Null(result.Error);
        Assert.True(result.Data!.HasBody);
        Assert.Equal("application/json", result.Data.ContentType);
        Assert.Contains("Authorization", result.Data.HeaderNames);
        Assert.Contains("Cookie", result.Data.HeaderNames);
        Assert.Contains("X-Correlation-Id", result.Data.HeaderNames);
    }

    [Fact]
    public async Task ExecuteApi_UnconfiguredBaseUrl_ReturnsSourceUnavailable()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = await testing.ExecuteApi(
            "GET", "/api/loans", null, null, null, null,
            dryRun: false, cancellationToken: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("source_unavailable", result.Error!.Code);
        Assert.Equal("low", result.Confidence);
    }

    [Fact]
    public async Task ExecuteApi_Delete_RejectedBeforeDispatch()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = await testing.ExecuteApi(
            "DELETE", "/api/loans/1", null, null, null, null,
            dryRun: false, cancellationToken: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("forbidden_by_policy", result.Error!.Code);
        Assert.Equal("medium", result.Confidence);
        Assert.Equal("api-testing", result.Source);
    }

    [Fact]
    public async Task ExecuteApi_InvalidRoute_ReturnsInvalidRouteMediumConfidence()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = await testing.ExecuteApi(
            "GET", "https://example.com/api", null, null, null, null,
            dryRun: true, cancellationToken: CancellationToken.None);

        Assert.NotNull(result.Error);
        Assert.Equal("invalid_route", result.Error!.Code);
        Assert.Equal("medium", result.Confidence);
    }

    [Fact]
    public void GenerateReport_Bug_ReturnsMarkdown()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = testing.GenerateReport(ReportKind.Bug,
            findings:
            [
                new BugFindingDto("GET /x", "high", "400", "200", "1. Call /x", "Validate")
            ]);

        Assert.Null(result.Error);
        Assert.Contains("| Endpoint | Severity |", result.Data);
        Assert.Contains("GET /x", result.Data);
    }

    [Fact]
    public void GenerateReport_EndpointScenarios_ReturnsMarkdownWithExpectedStatuses()
    {
        using var provider = BuildProvider();
        var testing = provider.GetRequiredService<IAspNetIntelligenceTestingCapabilities>();

        var result = testing.GenerateReport(ReportKind.EndpointScenarios,
            method: "GET", route: "/api/loans", requiredParameters: ["accessProfileId"]);

        Assert.Null(result.Error);
        Assert.Contains("| Expected status |", result.Data);
        Assert.Contains("400", result.Data);
        Assert.Contains("accessProfileId", result.Data);
    }

    [Fact]
    public async Task GetSnapshotInfo_ReturnsIdentityAndCounts()
    {
        var root = CreateSnapshotRoot();

        try
        {
            using var provider = BuildProvider(root);
            var schema = provider.GetRequiredService<IAspNetIntelligenceSchemaCapabilities>();

            var result = await schema.GetSnapshotInfo(CancellationToken.None);

            Assert.Null(result.Error);
            Assert.True(result.Data!.Found);
            Assert.Equal(1, result.Data.Schemas);
            Assert.Equal(1, result.Data.Tables);
            Assert.Equal(1, result.Data.Columns);
            Assert.StartsWith("sha256:", result.Data.Fingerprint);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task RefreshDiscoveryCatalog_EfSnapshot_RecordsSource()
    {
        var root = CreateSnapshotRoot();

        try
        {
            using var provider = BuildProvider(root);
            var service = provider.GetRequiredService<IAspNetIntelligenceServiceCapabilities>();

            var result = await service.RefreshDiscoveryCatalog("ef-snapshot", CancellationToken.None);

            Assert.Null(result.Error);
            Assert.Contains(result.Data!.Sources, s => s.Source == "ef-snapshot");
            Assert.Equal("medium", result.Confidence);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateSnapshotRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "aspnet-intel-tests", Guid.NewGuid().ToString("N"));
        var migrations = Path.Combine(root, "MigrationsManager", "Migrations");
        Directory.CreateDirectory(migrations);
        File.WriteAllText(Path.Combine(migrations, "LibDbContextModelSnapshot.cs"), """
            public class LibDbContextModelSnapshot
            {
                protected override void OnModelCreating(ModelBuilder modelBuilder)
                {
                    modelBuilder.Entity("Sample.Loan", b =>
                    {
                        b.ToTable("B_Loan", "loan");
                        b.Property<int>("Id").ValueGeneratedOnAdd();
                        b.HasKey("Id");
                    });
                }
            }
            """);
        return root;
    }

    private static ServiceProvider BuildProvider(string? root = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = root ?? "C:/tmp/not-used",
                ["TargetApp:MigrationsPath"] = "MigrationsManager/Migrations",
                ["TargetApp:SwaggerGroups"] = "Loan",
                ["Sql:TestDatabaseConfirmed"] = "false"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddAspNetIntelligenceModule(configuration);
        return services.BuildServiceProvider();
    }
}
