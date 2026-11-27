using AgentSession.MCP.AgentMemory.Contracts.Capabilities;
using AgentSession.MCP.Core.Errors;
using AgentSession.MCP.Core.Execution;
using AgentSession.MCP.Core.Security;

namespace AgentSession.MCP.MemoryHost;

public static class AgentMemoryModuleRegistrationDescriptor
{
    public static ModuleRegistrationDescriptor Value { get; } = new(
        "agent-memory",
        [typeof(IMemoryQueryCapabilities), typeof(IMemoryCommandCapabilities), typeof(IMemoryIndexCapabilities)],
        [
            Capability(MemoryToolNames.Status, CapabilityAccess.Read),
            Capability(MemoryToolNames.Remember, CapabilityAccess.Write),
            Capability(MemoryToolNames.Get, CapabilityAccess.Read),
            Capability(MemoryToolNames.Update, CapabilityAccess.Write),
            Capability(MemoryToolNames.Recall, CapabilityAccess.Read),
            Capability(MemoryToolNames.Delete, CapabilityAccess.Write),
            Capability(MemoryToolNames.Archive, CapabilityAccess.Write),
            Capability(MemoryToolNames.PrepareCompaction, CapabilityAccess.Write),
            Capability(MemoryToolNames.CommitCompaction, CapabilityAccess.Write),
            Capability(MemoryToolNames.Compact, CapabilityAccess.Write),
            Capability(MemoryToolNames.RecordEvent, CapabilityAccess.Write),
            Capability(MemoryToolNames.RecordOutcome, CapabilityAccess.Write),
            Capability(MemoryToolNames.Supersede, CapabilityAccess.Write),
            Capability(MemoryToolNames.Retire, CapabilityAccess.Write),
            Capability(MemoryToolNames.Promote, CapabilityAccess.Write),
            Capability(MemoryToolNames.ListReview, CapabilityAccess.Read),
            Capability(MemoryToolNames.MarkReviewed, CapabilityAccess.Write),
            Capability(MemoryToolNames.Cleanup, CapabilityAccess.Maintenance),
            Capability(MemoryToolNames.Reindex, CapabilityAccess.Maintenance),
            Capability(MemoryToolNames.RebuildIndexes, CapabilityAccess.Maintenance),
        ],
        ["canonical-memory-storage", "embedding-provider", "vector-index"],
        Enum.GetValues<ErrorCategory>().ToHashSet(),
        ["module", "operation", "result.category", "dependency"],
        ["unit", "integration", "contract", "architecture", "end-to-end"]);

    private static CapabilityDescriptor Capability(string id, CapabilityAccess access) =>
        new(id, access, new(id, true, new HashSet<string>([Scope(access)], StringComparer.Ordinal), ResourceAccessRequirement.RepositoryBound));

    private static string Scope(CapabilityAccess access) => $"mcp:agent-memory:{access.ToString().ToLowerInvariant()}";
}
