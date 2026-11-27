namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

/// <summary>A non-expired fingerprint-store entry exposed by <see cref="IFingerprintStore.Snapshot"/>.</summary>
public sealed record FingerprintEntryDto(string Source, string Fingerprint, DateTimeOffset ExpiresAtUtc);