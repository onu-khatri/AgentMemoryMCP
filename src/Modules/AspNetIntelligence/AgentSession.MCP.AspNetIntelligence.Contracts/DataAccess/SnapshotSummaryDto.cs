namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record SnapshotSummaryDto(int Schemas, int Tables, int Columns, int ForeignKeys, int Indexes, string Fingerprint);