namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record SnapshotInfoDto(string Name, string Assembly, string Context, string? Fingerprint, bool Found);