using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.AspNetIntelligence.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public class ServiceRegistrationTests
{
    [Fact]
    public void AddAspNetIntelligenceModule_RegistersAllCapabilityContracts()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TargetApp:SolutionRoot"] = "C:/tmp/not-used",
                ["TargetApp:SwaggerGroups"] = "Loan"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddAspNetIntelligenceModule(configuration);
        using var provider = services.BuildServiceProvider();

        Assert.NotNull(provider.GetService<IAspNetIntelligenceApiCapabilities>());
        Assert.NotNull(provider.GetService<IAspNetIntelligenceSchemaCapabilities>());
        Assert.NotNull(provider.GetService<IAspNetIntelligenceServiceCapabilities>());
        Assert.NotNull(provider.GetService<IAspNetIntelligenceTestingCapabilities>());
    }
}