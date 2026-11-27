using AgentSession.MCP.Core.Context;
using AgentSession.MCP.Infrastructure.Configuration;
using AgentSession.MCP.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OnuObservability.Hosting.Composition;
using OnuObservability.Mcp;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.Hosting;

/// <summary>
/// Shared stdio transport bootstrap. Each per-module host supplies its own service
/// registrations and scopes and calls RunAsync.
/// </summary>
public static class StdioHostLauncher
{
    public static async Task RunAsync(
        string[] args,
        string serviceName,
        string serviceNamespace,
        IReadOnlySet<string> scopes,
        Action<IServiceCollection, IConfiguration> configureServices,
        Action<IMcpServerBuilder, IConfiguration> configureProtocol)
    {
        var builder = Host.CreateApplicationBuilder(args);
        builder.Services.Configure<Microsoft.Extensions.Hosting.HostOptions>(options =>
        {
            var seconds = builder.Configuration.GetValue<int?>($"{HostingOptions.SectionName}:ShutdownTimeoutSeconds") ?? 10;
            options.ShutdownTimeout = TimeSpan.FromSeconds(seconds);
        });
        builder.Services
            .AddOptions<HostingOptions>()
            .Bind(builder.Configuration.GetSection(HostingOptions.SectionName))
            .Validate(HostingOptions.IsValid, "Host configuration is invalid. Check rate-limit and shutdown settings.")
            .ValidateOnStart();
        builder.Services.AddSingleton<AgentSession.MCP.Protocol.Filters.ICapabilityRateLimiter, StdioCapabilityRateLimiter>();
        builder.Services.AddHealthChecks().AddCheck<HostReadinessCheck>("storage", tags: ["ready"]);
        builder.Logging.ClearProviders();
        builder.AddServiceDefaults(serviceName);
        var observabilityConfiguration = new ConfigurationBuilder()
            .AddConfiguration(builder.Configuration)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OnuObservability:ServiceName"] = serviceName,
                ["OnuObservability:ServiceNamespace"] = serviceNamespace,
                ["OnuObservability:ExporterEnabled"] = "false",
                ["OnuObservability:LocalJsonLoggingEnabled"] = "true",
                ["OnuObservability:Mcp:StdioSafeLogging"] = "true"
            })
            .Build();

        configureServices(builder.Services, builder.Configuration);

        // Stdio has one authenticated process identity; the scoped protocol pipeline reads this
        // process context without allowing a singleton pipeline to capture a scoped accessor.
        builder.Services.TryAddSingleton<IPlatformRequestContextAccessor, PlatformRequestContextAccessor>();

        var standardInput = new EofSignalingReadStream(Console.OpenStandardInput());
        var standardOutput = Console.OpenStandardOutput();
        var mcp = builder.Services
            .AddMcpServer()
            .WithStreamServerTransport(standardInput, standardOutput);
        mcp.WithOnuObservability(builder.Services.AddOnuObservability(observabilityConfiguration));
        configureProtocol(mcp, builder.Configuration);

        using var host = builder.Build();
        var lifetime = host.Services.GetRequiredService<IHostApplicationLifetime>();
        standardInput.OnEndOfStream = lifetime.StopApplication;
        var accessor = host.Services.GetRequiredService<IPlatformRequestContextAccessor>();
        var repository = host.Services.GetRequiredService<IOptions<RepositoryOptions>>().Value;
        accessor.Set(new PlatformRequestContext(
            new ClientIdentity("stdio"),
            null,
            null,
            scopes.ToHashSet(StringComparer.Ordinal),
            new RepositoryResource(repository.Id),
            "stdio"));

        try
        {
            await host.RunAsync();
        }
        finally
        {
            accessor.Clear();
            await standardInput.DisposeAsync();
            await standardOutput.DisposeAsync();
        }
    }

    internal sealed class EofSignalingReadStream(Stream inner) : Stream
    {
        private Action? onEndOfStream;
        private int signaled;

        public Action? OnEndOfStream { set => onEndOfStream = value; }
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set => inner.Position = value; }
        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => SignalIfEof(inner.Read(buffer, offset, count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            SignalIfEof(await inner.ReadAsync(buffer, cancellationToken));
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            SignalIfEof(await inner.ReadAsync(buffer, offset, count, cancellationToken));
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
        public override async ValueTask DisposeAsync() { await inner.DisposeAsync(); GC.SuppressFinalize(this); }
        private int SignalIfEof(int bytesRead)
        {
            if (bytesRead == 0 && Interlocked.Exchange(ref signaled, 1) == 0) onEndOfStream?.Invoke();
            return bytesRead;
        }
    }
}