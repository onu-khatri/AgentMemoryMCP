namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record SnapshotStatusDto(bool Found, string Name, string Assembly, string Context, string? Fingerprint);