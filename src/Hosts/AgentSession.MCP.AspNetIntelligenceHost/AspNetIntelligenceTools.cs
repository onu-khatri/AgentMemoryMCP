using System.ComponentModel;
using AgentSession.MCP.AspNetIntelligence.Contracts.Api;
using AgentSession.MCP.AspNetIntelligence.Contracts.Capabilities;
using AgentSession.MCP.Core.Tooling;
using AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;
using AgentSession.MCP.Core.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Relational;
using AgentSession.MCP.AspNetIntelligence.Contracts.Service;
using AgentSession.MCP.AspNetIntelligence.Contracts.Testing;
using ModelContextProtocol.Server;

namespace AgentSession.MCP.AspNetIntelligenceHost;

/// <summary>
/// ASP.NET intelligence MCP tool surface. Split into per-group partials:
/// Api (Swagger/routes), Schema (EF/snapshot/migrations/drift), Service (diagnostics/docker),
/// and Testing (request execution + reports).
/// </summary>
public sealed partial class AspNetIntelligenceTools
{
    private readonly IAspNetIntelligenceApiCapabilities _api;
    private readonly IAspNetIntelligenceSchemaCapabilities _schema;
    private readonly IAspNetIntelligenceServiceCapabilities _service;
    private readonly IAspNetIntelligenceTestingCapabilities _testing;

    public AspNetIntelligenceTools(
        IAspNetIntelligenceApiCapabilities api,
        IAspNetIntelligenceSchemaCapabilities schemaCapabilities,
        IAspNetIntelligenceServiceCapabilities service,
        IAspNetIntelligenceTestingCapabilities testing)
    {
        _api = api;
        _schema = schemaCapabilities;
        _service = service;
        _testing = testing;
    }
}