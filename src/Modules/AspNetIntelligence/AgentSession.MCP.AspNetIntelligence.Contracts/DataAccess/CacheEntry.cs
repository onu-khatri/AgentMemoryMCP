namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public sealed record CacheEntry(string Fingerprint, string Data, DateTimeOffset ExpiresAtUtc);