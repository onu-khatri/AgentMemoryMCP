using System.ComponentModel;
using System.Reflection;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;
using AgentSession.MCP.SourceCodeAnalysis.DependencyInjection;
using AgentSession.MCP.SourceCodeAnalysisHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.SourceCodeAnalysis.Tests;

public class SourceCodeAnalysisManifestTests
{
    [Fact]
    public void RegistrationDescriptor_ExposesExactly17Capabilities()
    {
        var descriptor = SourceCodeAnalysisModuleRegistrationDescriptor.Value;

        Assert.Equal("source-code-analysis", descriptor.ModuleId);
        Assert.Equal(17, descriptor.Capabilities.Count);
    }

    [Fact]
    public void RegistrationDescriptor_HasUniqueOperationIds()
    {
        var ids = SourceCodeAnalysisModuleRegistrationDescriptor.Value.Capabilities
            .Select(c => c.OperationId)
            .ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void ToolSurface_ExposesExactly17Tools()
    {
        var tools = typeof(SourceCodeAnalysisTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(17, tools.Length);
        Assert.Equal(17, tools.Distinct(StringComparer.Ordinal).Count());
        Assert.Contains("ForceWarmUp", tools);
        Assert.DoesNotContain("get_controller_dependency_graph", tools);
        Assert.DoesNotContain("get_endpoint_authorization", tools);
        Assert.DoesNotContain("find_tests_for_symbol", tools);
        Assert.DoesNotContain("code_symbol_at", tools);
        Assert.DoesNotContain("get_source_code", tools);
        Assert.DoesNotContain("trace_method_data_flow", tools);
        Assert.DoesNotContain("get_changed_symbols", tools);
        Assert.DoesNotContain("analyze_diff_impact", tools);
        Assert.DoesNotContain("trace_endpoint_to_services", tools);
        Assert.DoesNotContain("trace_endpoint_to_tables", tools);
        Assert.DoesNotContain("search_controller_actions", tools);
    }

    [Fact]
    public void EveryTool_HasDescription()
    {
        var methods = typeof(SourceCodeAnalysisTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null);

        Assert.All(methods, m => Assert.False(string.IsNullOrWhiteSpace(m.GetCustomAttribute<DescriptionAttribute>()?.Description)));
    }

    [Fact]
    public void AddSourceCodeAnalysisModule_RegistersCapabilityContract()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = "C:/tmp/not-used"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSourceCodeAnalysisModule(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<ISourceCodeAnalysisCapabilities>());
    }
}