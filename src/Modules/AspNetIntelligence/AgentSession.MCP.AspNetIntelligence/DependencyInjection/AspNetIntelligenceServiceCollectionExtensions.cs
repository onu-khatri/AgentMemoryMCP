using AgentSession.MCP.AspNetIntelligence.Caching;
using AgentSession.MCP.AspNetIntelligence.Capabilities;
using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Docker;
using AgentSession.MCP.AspNetIntelligence.Ef;
using AgentSession.MCP.AspNetIntelligence.Security;
using AgentSession.MCP.DatabaseQuery.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;

namespace AgentSession.MCP.AspNetIntelligence.DependencyInjection;

public static class AspNetIntelligenceServiceCollectionExtensions
{
    public static IServiceCollection AddAspNetIntelligenceModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<McpServerOptions>(configuration.GetSection(McpServerOptions.Section));
        services.Configure<TargetAppOptions>(configuration.GetSection(TargetAppOptions.Section));
        services.Configure<RequestAuthOptions>(configuration.GetSection(RequestAuthOptions.Section));
        services.Configure<DockerOptions>(configuration.GetSection(DockerOptions.Section));

        services.PostConfigure<TargetAppOptions>(options =>
        {
            var raw = configuration["TargetApp:SwaggerGroups"];
            if (!string.IsNullOrWhiteSpace(raw))
            {
                options.SwaggerGroups = raw
                    .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToList();
            }
        });

        services.AddDatabaseQueryModule(configuration);

        services.TryAddSingleton<OpenApiCatalogReader>();
        services.TryAddSingleton<IOpenApiCatalogReader>(sp => sp.GetRequiredService<OpenApiCatalogReader>());
        services.TryAddSingleton<ControllerScanner>();
        services.TryAddSingleton<IControllerScanner>(sp => sp.GetRequiredService<ControllerScanner>());
        services.TryAddSingleton<RouteCatalog>();
        services.TryAddSingleton<SnapshotParser>();
        services.TryAddSingleton<ISnapshotParser>(sp => sp.GetRequiredService<SnapshotParser>());
        services.TryAddSingleton<MigrationScanner>();
        services.TryAddSingleton<IMigrationScanner>(sp => sp.GetRequiredService<MigrationScanner>());
        services.TryAddSingleton<SchemaComparer>();
        services.TryAddSingleton<ISchemaComparer>(sp => sp.GetRequiredService<SchemaComparer>());
        services.TryAddSingleton<FingerprintStore>();
        services.TryAddSingleton<IFingerprintStore>(sp => sp.GetRequiredService<FingerprintStore>());
        services.TryAddSingleton<DiscoveryFingerprintRecorder>();
        services.TryAddSingleton<AuditLogger>();
        services.TryAddSingleton<EndpointPatternMatcher>();
        services.TryAddSingleton<DockerClient>();
        services.TryAddSingleton<RequestAuth>();
        services.TryAddSingleton<IRequestAuth>(sp => sp.GetRequiredService<RequestAuth>());
        services.TryAddSingleton<TokenProvider>();
        services.TryAddSingleton<ITokenProvider>(sp => sp.GetRequiredService<TokenProvider>());

        services.Configure<HttpStandardResilienceOptions>(configuration.GetSection("Resilience"));

        AddResilientClient(services, "readonly", allowAutoRedirect: false);
        AddResilientClient(services, "swagger", allowAutoRedirect: true);
        AddResilientClient(services, "mutation", allowAutoRedirect: false);
        AddResilientClient(services, "token", allowAutoRedirect: false);

        services.TryAddSingleton<ApiCapabilities>();
        services.TryAddSingleton<IAspNetIntelligenceApiCapabilities>(sp => sp.GetRequiredService<ApiCapabilities>());
        services.TryAddSingleton<SchemaCapabilities>();
        services.TryAddSingleton<IAspNetIntelligenceSchemaCapabilities>(sp => sp.GetRequiredService<SchemaCapabilities>());
        services.TryAddSingleton<ServiceCapabilities>();
        services.TryAddSingleton<IAspNetIntelligenceServiceCapabilities>(sp => sp.GetRequiredService<ServiceCapabilities>());
        services.TryAddSingleton<TestingCapabilities>();
        services.TryAddSingleton<IAspNetIntelligenceTestingCapabilities>(sp => sp.GetRequiredService<TestingCapabilities>());

        return services;
    }

    private static void AddResilientClient(IServiceCollection services, string name, bool allowAutoRedirect)
    {
        services.AddHttpClient(name, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        })
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = allowAutoRedirect })
        .AddStandardResilienceHandler();
    }
}