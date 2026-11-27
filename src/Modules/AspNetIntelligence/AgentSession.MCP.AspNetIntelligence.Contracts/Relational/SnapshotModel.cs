using AgentSession.MCP.Core.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public sealed record SnapshotModel(
    IReadOnlyList<RelationalTableDto> Tables,
    string Fingerprint,
    IReadOnlyList<string> Warnings);
