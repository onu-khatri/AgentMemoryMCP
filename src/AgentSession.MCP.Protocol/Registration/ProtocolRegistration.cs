using AgentSession.MCP.Core.Execution;
using AgentSession.MCP.Protocol.Filters;
using AgentSession.MCP.Core.Context;
using AgentSession.MCP.Protocol.Errors;
using AgentSession.MCP.Protocol.Mapping;
using AgentSession.MCP.Protocol.Validation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.Protocol.Registration;

/// <summary>
/// Module-neutral protocol wiring shared by every host. A host registers its own
/// tools (via <c>WithTools&lt;T&gt;()</c>) and then calls <see cref="AddProtocolCore"/>
/// with its own module's capability descriptors. This wires the scoped adapter pipeline,
/// the capability catalog (authorization/visibility), and the manifest assertion without
/// <c>AgentSession.MCP.Protocol</c> depending on any module contract.
/// </summary>
public static class ProtocolRegistration
{
    public static IMcpServerBuilder AddProtocolCore(
        this IMcpServerBuilder builder,
        IReadOnlyList<CapabilityDescriptor> capabilities)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(capabilities);

        builder.Services.TryAddSingleton<ProtocolBoundsOptions>();
        builder.Services.TryAddScoped<ProtocolAdapterPipeline>();

        var catalog = new CapabilityCatalog();
        catalog.Register(capabilities);
        builder.Services.AddSingleton<ICapabilityCatalog>(catalog);

        var expectedToolNames = capabilities.Select(c => c.OperationId).ToHashSet(StringComparer.Ordinal);

        builder.WithRequestFilters(filters =>
        {
            filters.AddListToolsFilter(next => async (context, cancellationToken) =>
            {
                var result = await next(context, cancellationToken);
                return CapabilityVisibilityFilter.FilterVisible(result, context.Server.Services!);
            });
            filters.AddCallToolFilter(next => (context, cancellationToken) =>
                InvokeAuthorizedToolAsync(next, context, cancellationToken));
        });

        builder.Services.AddOptions<McpServerOptions>()
            .Configure(options => options.Capabilities = new ServerCapabilities { Tools = new ToolsCapability() })
            .PostConfigure(options =>
            {
                var names = options.ToolCollection?.PrimitiveNames ?? [];
                if (names.Distinct(StringComparer.Ordinal).Count() != names.Count ||
                    !expectedToolNames.IsSubsetOf(names) ||
                    options.ResourceCollection is not null && !options.ResourceCollection.IsEmpty ||
                    options.PromptCollection is not null && !options.PromptCollection.IsEmpty)
                    throw new InvalidOperationException($"The MCP capability manifest is missing required tools, contains duplicate tool names, or declares resources/prompts (tools={names.Count}, resources={options.ResourceCollection?.Count ?? -1}, prompts={options.PromptCollection?.Count ?? -1}).");
            });
        return builder;
    }

    private static async ValueTask<CallToolResult> InvokeAuthorizedToolAsync(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next,
        RequestContext<CallToolRequestParams> context,
        CancellationToken cancellationToken)
    {
        var services = context.Server.Services!;
        var accessor = services.GetRequiredService<IPlatformRequestContextAccessor>();
        var catalog = services.GetRequiredService<ICapabilityCatalog>();
        var request = accessor.Current;
        CapabilityAuthorizationFilter.Require(catalog, request, context.Params.Name);

        var limiter = services.GetService<ICapabilityRateLimiter>();
        if (limiter is not null && !await limiter.TryAcquireAsync(request, context.Params.Name, cancellationToken))
            return ProtocolResultMapping.Error("rate_limited");

        return await next(context, cancellationToken);
    }
}