using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.SourceCodeAnalysis.Capabilities;
using AgentSession.MCP.SourceCodeAnalysis.Catalog;
using AgentSession.MCP.SourceCodeAnalysis.Configuration;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.SourceCodeAnalysis.DependencyInjection;

public static class SourceCodeAnalysisServiceCollectionExtensions
{
    public static IServiceCollection AddSourceCodeAnalysisModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<CodeSearchOptions>(configuration.GetSection(CodeSearchOptions.Section));
        services.Configure<SourceCodeAnalysisOptions>(configuration.GetSection(SourceCodeAnalysisOptions.Section));
        services.Configure<EndpointTraceOptions>(configuration.GetSection(EndpointTraceOptions.Section));

        // Binds the target app identity; SourceCodeAnalysis shares the AspNetIntelligence
        // TargetAppOptions but is its own host, so it must bind the section itself.
        services.Configure<TargetAppOptions>(configuration.GetSection(TargetAppOptions.Section));
        services.PostConfigure<TargetAppOptions>(ApplySolutionRootFallback);

        // Shared source-analysis / snapshot pieces sourced from the AspNetIntelligence module.
        services.TryAddSingleton<AuditLogger>();
        services.TryAddSingleton<ControllerScanner>();
        services.TryAddSingleton<IControllerScanner>(sp => sp.GetRequiredService<ControllerScanner>());
        services.TryAddSingleton<SnapshotParser>();
        services.TryAddSingleton<AgentSession.MCP.AspNetIntelligence.Contracts.Relational.ISnapshotParser>(sp => sp.GetRequiredService<SnapshotParser>());

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<AnalysisMemoryRegistry>();
        services.TryAddSingleton<SnapshotFragmentStore>();
        services.TryAddSingleton<MemoryReleaseController>();
        services.TryAddSingleton<SnapshotBuilder>();
        services.TryAddSingleton<InProcessWarmupExecutor>();
        services.TryAddSingleton<IWarmupExecutor>(sp => sp.GetRequiredService<InProcessWarmupExecutor>());
        services.TryAddSingleton<WarmupCoordinator>();

        services.TryAddSingleton<SolutionWorkspace>();
        services.TryAddSingleton<AnalysisWarmupState>();
        services.TryAddSingleton<AnalysisReadinessService>();
        services.TryAddSingleton<CodeSearchService>();
        services.TryAddSingleton<SolutionOverviewService>();
        services.TryAddSingleton<SourceCodeReaderService>();
        services.TryAddSingleton<CallGraphService>();
        services.TryAddSingleton<ServiceRegistrationService>();
        services.TryAddSingleton<DbContextModelService>();
        services.TryAddSingleton<EndpointTraceService>();
        services.TryAddSingleton<EndpointCatalogService>();
        services.TryAddSingleton<GitDiffService>();
        services.TryAddSingleton<ChangeImpactService>();
        services.TryAddSingleton<TestDiscoveryService>();
        services.TryAddSingleton<ExceptionFlowService>();
        services.TryAddSingleton<AuthorizationService>();
        services.TryAddSingleton<ConfigurationUsageService>();
        services.TryAddSingleton<DataFlowService>();

        services.TryAddSingleton<SourceCodeAnalysisCapabilities>();
        services.TryAddSingleton<ISourceCodeAnalysisCapabilities>(sp => sp.GetRequiredService<SourceCodeAnalysisCapabilities>());

        return services;
    }

    /// <summary>
    /// Makes the module self-targeting: an explicitly configured <see cref="TargetAppOptions.SolutionRoot"/>
    /// is normalized to an absolute path and kept authoritative, while an unset root falls back to the
    /// nearest repository root (the directory containing a repository marker) so the server analyzes the
    /// repository the agent is working in, regardless of the launch directory or subfolder depth.
    /// </summary>
    private static void ApplySolutionRootFallback(TargetAppOptions options)
    {
        var configured = options.SolutionRoot?.Trim();
        if (!string.IsNullOrWhiteSpace(configured))
        {
            options.SolutionRoot = Path.GetFullPath(configured);
            return;
        }

        options.SolutionRoot = ResolveRepositoryRoot();
    }

    private static string ResolveRepositoryRoot()
    {
        var current = Directory.GetCurrentDirectory();

        for (var directory = new DirectoryInfo(current); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, ".git")) ||
                Directory.Exists(Path.Combine(directory.FullName, ".git")) ||
                File.Exists(Path.Combine(directory.FullName, "Directory.Build.props")) ||
                Directory.EnumerateFiles(directory.FullName, "*.slnx").Any() ||
                Directory.EnumerateFiles(directory.FullName, "*.sln").Any())
            {
                return directory.FullName;
            }
        }

        return current;
    }
}