namespace AgentSession.MCP.DatabaseQuery.Contracts.Service;

/// <summary>Consolidated identity, reachability, and applied-migration facts for the configured database.</summary>
public sealed record DatabaseInfoDto(
    string? Server,
    string? Catalog,
    bool UsesIntegratedSecurity,
    bool SqlReachable,
    int? AppliedMigrationCount,
    string? LatestAppliedMigrationId,
    bool PendingDetectionAvailable,
    string PendingDetectionMode);

