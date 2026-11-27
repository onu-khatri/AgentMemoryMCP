using System.Globalization;
using AgentSession.MCP.Hosting;
using AgentSession.MCP.Infrastructure.DependencyInjection;
using AgentSession.MCP.Protocol.Registration;
using AgentSession.MCP.SourceCodeAnalysis.DependencyInjection;
using AgentSession.MCP.SourceCodeAnalysis.Roslyn;
using AgentSession.MCP.SourceCodeAnalysisHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    Console.Error.WriteLine($"source-code-analysis unhandled exception: {e.ExceptionObject}");
};

TaskScheduler.UnobservedTaskException += (_, e) =>
{
    Console.Error.WriteLine($"source-code-analysis unobserved task exception: {e.Exception}");
    e.SetObserved();
};

if (args.Any(argument => argument.Equals("--warmup-only", StringComparison.OrdinalIgnoreCase)))
{
    var snapshotArgument = args
        .FirstOrDefault(argument => argument.StartsWith("--snapshot-id=", StringComparison.OrdinalIgnoreCase));
    var snapshotId = snapshotArgument is null
        ? null
        : snapshotArgument["--snapshot-id=".Length..];

    var startedAtArgument = args
        .FirstOrDefault(argument => argument.StartsWith("--warmup-started-at=", StringComparison.OrdinalIgnoreCase));
    var startedAt = startedAtArgument is not null
                    && DateTimeOffset.TryParse(
                        startedAtArgument["--warmup-started-at=".Length..],
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind,
                        out var parsedStartedAt)
        ? parsedStartedAt
        : DateTimeOffset.UtcNow;

    var forwarded = args
        .Where(argument => !argument.Equals("--warmup-only", StringComparison.OrdinalIgnoreCase))
        .Where(argument => !argument.StartsWith("--snapshot-id=", StringComparison.OrdinalIgnoreCase))
        .Where(argument => !argument.StartsWith("--warmup-started-at=", StringComparison.OrdinalIgnoreCase))
        .ToArray();

    var builder = Host.CreateApplicationBuilder(forwarded);
    builder.Services.AddAgentSessionInfrastructure(builder.Configuration);
    builder.Services.AddSourceCodeAnalysisModule(builder.Configuration);
    using var host = builder.Build();

    var snapshotBuilder = host.Services.GetRequiredService<SnapshotBuilder>();
    var workspace = host.Services.GetRequiredService<SolutionWorkspace>();
    await snapshotBuilder.BuildAsync(
        string.IsNullOrWhiteSpace(snapshotId) ? workspace.GetSnapshotId() : snapshotId,
        startedAt,
        "child",
        CancellationToken.None);
    return;
}

await StdioHostLauncher.RunAsync(
    args,
    serviceName: "agent-session-mcp-source-code-analysis-stdio",
    serviceNamespace: "source-code-analysis",
    scopes: new HashSet<string>(["mcp:source-code-analysis:read"], StringComparer.Ordinal),
    configureServices: (services, configuration) =>
    {
        services.AddAgentSessionInfrastructure(configuration);
        services.AddSourceCodeAnalysisModule(configuration);
        services.Replace(ServiceDescriptor.Singleton<IWarmupExecutor, ProcessWarmupExecutor>());
        services.AddHostedService<SourceCodeAnalysisWarmupService>();
        services.AddHostedService<AnalysisMemoryGovernor>();
    },
    configureProtocol: (mcp, _) => mcp
        .WithTools<SourceCodeAnalysisTools>()
        .AddProtocolCore(SourceCodeAnalysisModuleRegistrationDescriptor.Value.Capabilities));
