using AgentSession.MCP.Core.Errors;
using AgentSession.MCP.Core.Execution;
using AgentSession.MCP.Core.Security;
using AgentSession.MCP.DatabaseQuery.Contracts.Capabilities;

namespace AgentSession.MCP.DatabaseQueryHost;

public static class DatabaseQueryModuleRegistrationDescriptor
{
    public static ModuleRegistrationDescriptor Value { get; } = new(
        "database-query",
        [typeof(IDatabaseQueryCapabilities)],
        [
            Capability(DatabaseQueryToolNames.GetDatabaseInfo, CapabilityAccess.Read),
            Capability(DatabaseQueryToolNames.QueryTableRecords, CapabilityAccess.Read),
            Capability(DatabaseQueryToolNames.ListMigrations, CapabilityAccess.Read),
        ],
        ["mssql-database"],
        Enum.GetValues<ErrorCategory>().ToHashSet(),
        ["module", "operation", "result.category"],
        ["unit", "integration", "contract", "architecture", "end-to-end"]);

    private static CapabilityDescriptor Capability(string id, CapabilityAccess access) =>
        new(id, access, new(id, true, new HashSet<string>([Scope(access)], StringComparer.Ordinal), ResourceAccessRequirement.None));

    private static string Scope(CapabilityAccess access) => $"mcp:database-query:{access.ToString().ToLowerInvariant()}";
}