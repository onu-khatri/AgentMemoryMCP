using AgentSession.MCP.Core.Errors;
using AgentSession.MCP.Core.Execution;
using AgentSession.MCP.Core.Security;
using AgentSession.MCP.Session.Contracts.Capabilities;

namespace AgentSession.MCP.SessionHost;

public static class SessionModuleRegistrationDescriptor
{
    public static ModuleRegistrationDescriptor Value { get; } = new(
        "session",
        [typeof(ISessionLifecycleCapabilities), typeof(ISessionCoordinationCapabilities), typeof(ISessionResumeCapabilities)],
        [
            Capability(SessionToolNames.CreateOrActivateSession, CapabilityAccess.Write),
            Capability(SessionToolNames.ListAgentSessions, CapabilityAccess.Read),
            Capability(SessionToolNames.AppendAgentMemory, CapabilityAccess.Write),
            Capability(SessionToolNames.CoordinateAgentTask, CapabilityAccess.Write),
            Capability(SessionToolNames.ResumeAgentSession, CapabilityAccess.Read),
            Capability(SessionToolNames.CheckpointAgentSession, CapabilityAccess.Write),
        ],
        ["managed-transaction-store", "configured-repository-resource", "canonical-session-storage"],
        Enum.GetValues<ErrorCategory>().ToHashSet(),
        ["module", "operation", "result.category", "dependency"],
        ["unit", "integration", "contract", "architecture", "end-to-end"]);

    private static CapabilityDescriptor Capability(string id, CapabilityAccess access) =>
        new(id, access, new(id, true, new HashSet<string>([Scope(access)], StringComparer.Ordinal), ResourceAccessRequirement.RepositoryBound));

    private static string Scope(CapabilityAccess access) => $"mcp:session:{access.ToString().ToLowerInvariant()}";
}
