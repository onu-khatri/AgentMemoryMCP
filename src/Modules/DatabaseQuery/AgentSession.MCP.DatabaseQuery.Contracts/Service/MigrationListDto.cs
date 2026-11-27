namespace AgentSession.MCP.DatabaseQuery.Contracts.Service;

/// <summary>Migration list filter; validated from the tool argument.</summary>
public enum MigrationState
{
    Applied,
    Pending,
    All
}

/// <summary>A bounded page of migration ids plus applied-count and latest-id metadata.</summary>
public sealed record MigrationListDto(
    string State,
    int TotalCount,
    int Offset,
    int Limit,
    IReadOnlyList<string> Items,
    int AppliedCount,
    string? LatestAppliedMigrationId,
    bool PendingDetectionAvailable,
    string PendingDetectionMode);

