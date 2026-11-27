namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public enum MigrationState
{
    Applied,
    Pending,
    All
}

public sealed record MigrationPageDto(
    string State,
    int TotalCount,
    IReadOnlyList<MigrationInfo> Items,
    bool PendingDetectionAvailable,
    string PendingDetectionMode);
