namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record SnapshotOverviewDto(
    bool Found,
    string Name,
    string Assembly,
    string Context,
    string? Fingerprint,
    int Schemas,
    int Tables,
    int Columns,
    int ForeignKeys,
    int Indexes);
