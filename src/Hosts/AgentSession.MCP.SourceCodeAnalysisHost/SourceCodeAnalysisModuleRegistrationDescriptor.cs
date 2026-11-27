using AgentSession.MCP.Core.Errors;
using AgentSession.MCP.Core.Execution;
using AgentSession.MCP.Core.Security;
using AgentSession.MCP.SourceCodeAnalysis.Contracts.Capabilities;

namespace AgentSession.MCP.SourceCodeAnalysisHost;

public static class SourceCodeAnalysisModuleRegistrationDescriptor
{
    public static ModuleRegistrationDescriptor Value { get; } = new(
        "source-code-analysis",
        [typeof(ISourceCodeAnalysisCapabilities)],
        [
            Capability(SourceCodeAnalysisToolNames.CodeSearch, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.CodeSymbol, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.GetSolutionOverview, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.GetFileContent, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.SearchCodeText, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.GetMethodCallGraph, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.SearchRuntimeRoutes, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.TraceEndpointExecution, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.GetServiceRegistrations, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.ResolveServiceImplementation, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.GetDbContextModel, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.FindDatabaseOperations, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.AnalyzeChangeImpact, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.GetCompilationDiagnostics, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.TraceExceptionFlow, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.FindConfigurationUsage, CapabilityAccess.Read),
            Capability(SourceCodeAnalysisToolNames.ForceWarmUp, CapabilityAccess.Read),
        ],
        ["source-code", "generated-controllers"],
        Enum.GetValues<ErrorCategory>().ToHashSet(),
        ["module", "operation", "result.category"],
        ["unit", "integration", "contract", "architecture", "end-to-end"]);

    private static CapabilityDescriptor Capability(string id, CapabilityAccess access) =>
        new(id, access, new(id, true, new HashSet<string>([Scope(access)], StringComparer.Ordinal), ResourceAccessRequirement.None));

    private static string Scope(CapabilityAccess access) => $"mcp:source-code-analysis:{access.ToString().ToLowerInvariant()}";
}
