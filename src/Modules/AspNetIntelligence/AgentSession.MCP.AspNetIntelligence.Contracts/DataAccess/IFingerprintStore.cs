namespace AgentSession.MCP.AspNetIntelligence.Contracts.DataAccess;

public interface IFingerprintStore
{
    void Set(string key, string fingerprint, string data, TimeSpan ttl);
    CacheEntry? Get(string key);
    int Invalidate(string prefix);
    IReadOnlyList<FingerprintEntryDto> Snapshot();
}