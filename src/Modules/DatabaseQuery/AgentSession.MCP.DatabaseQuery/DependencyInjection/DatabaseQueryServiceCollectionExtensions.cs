using AgentSession.MCP.DatabaseQuery.Capabilities;
using AgentSession.MCP.DatabaseQuery.Configuration;
using AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;
using AgentSession.MCP.DatabaseQuery.Contracts.DataAccess;
using AgentSession.MCP.DatabaseQuery.Sql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AgentSession.MCP.DatabaseQuery.DependencyInjection;

public static class DatabaseQueryServiceCollectionExtensions
{
    public static IServiceCollection AddDatabaseQueryModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<SqlOptions>(configuration.GetSection(SqlOptions.Section));

        services.PostConfigure<SqlOptions>(options =>
        {
            var raw = configuration["Sql:QueryTableBlocklist"];
            if (string.IsNullOrWhiteSpace(raw))
            {
                options.QueryTableBlocklist = [];
                return;
            }

            options.QueryTableBlocklist = raw
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        });

        services.TryAddSingleton<SqlConnectionResolver>();
        services.TryAddSingleton<ISqlConnectionResolver>(sp => sp.GetRequiredService<SqlConnectionResolver>());
        services.TryAddSingleton<ISqlSafetyGuard>(sp =>
        {
            var opts = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<SqlOptions>>().Value;
            var allowed = (opts.AllowedDestructiveCommands ?? string.Empty)
                .Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return new SqlSafetyGuard(allowed);
        });
        services.TryAddSingleton<DataQueryReader>();
        services.TryAddSingleton<IDataQueryReader>(sp => sp.GetRequiredService<DataQueryReader>());
        services.TryAddSingleton<SqlCatalogReader>();
        services.TryAddSingleton<ISqlCatalogReader>(sp => sp.GetRequiredService<SqlCatalogReader>());

        services.TryAddSingleton<DatabaseQueryCapabilities>();
        services.TryAddSingleton<IDatabaseQueryCapabilities>(sp => sp.GetRequiredService<DatabaseQueryCapabilities>());

        return services;
    }
}